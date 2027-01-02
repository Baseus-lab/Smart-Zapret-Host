// SPDX-License-Identifier: GPL-3.0-only
//! Smart Zapret A35. The caller owns the connection and the write buffer.
#![cfg_attr(not(test), no_std)]
use core::ffi::{c_int,c_long};
use core::ptr;
use core::sync::atomic::{AtomicU32,Ordering};
static SPLIT: AtomicU32 = AtomicU32::new(0);
static SKIP: AtomicU32 = AtomicU32::new(0);
#[no_mangle]
pub extern "C" fn smart_tls_read(i:u32)->u32 {
    if i==0 { SPLIT.load(Ordering::Relaxed) } else { SKIP.load(Ordering::Relaxed) }
}
#[no_mangle]
pub extern "C" fn smart_tls_reset() {
    SPLIT.store(0,Ordering::Relaxed);
    SKIP.store(0,Ordering::Relaxed);
}

#[cfg(not(test))]
#[panic_handler]
fn abort_on_panic(_: &core::panic::PanicInfo) -> ! {
    extern "C" { fn abort() -> !; }
    unsafe { abort() }
}

/// Return the offset in the supplied record, or decline without mutation.
/// A second call may see a continuation of an already split handshake.
fn boundary(header: &[u8;5], len: usize, capacity: usize, pos: usize) -> Option<usize> {
    let count = u16::from_be_bytes([header[3], header[4]]) as usize;
    if header[0]!=22 || header[1]!=3 || header[2]>4 ||
       count>16384 || count+5>len || pos==0 || pos>=count ||
       len.checked_add(5)? > capacity {return None;}
    Some(count-pos)
}

/// # Safety
/// Caller provides a uniquely writable allocation of capacity bytes,
/// with its first len bytes initialized. No pointer is retained.
#[no_mangle]
pub unsafe extern "C" fn part_tls(buf:*mut u8, capacity:usize, len:isize, pos:c_long)->c_int {
    let result=split_record(buf,capacity,len,pos);
    let counter=if result==5 { &SPLIT } else { &SKIP };
    counter.fetch_add(1,Ordering::Relaxed);
    result
}

unsafe fn split_record(buf:*mut u8, capacity:usize, len:isize, pos:c_long)->c_int {
    if buf.is_null() || len<5 || pos<=0 || capacity>isize::MAX as usize ||
        len as usize>capacity {return 0;}
    let n=len as usize;
    let at=pos as usize;
    let header=ptr::read(buf.cast::<[u8;5]>());
    let Some(rest)=boundary(&header,n,capacity,at) else {return 0;};
    let cut=5+at;
    // Shift all following records too, including any partially buffered bytes.
    ptr::copy(buf.add(cut),buf.add(cut+5),n-cut);
    ptr::copy_nonoverlapping(buf,buf.add(cut),3);
    ptr::copy_nonoverlapping((at as u16).to_be_bytes().as_ptr(),buf.add(3),2);
    ptr::copy_nonoverlapping((rest as u16).to_be_bytes().as_ptr(),buf.add(cut+3),2);
    5
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn round_trip() {
        for size in [2usize,3,33,255,256,512,1024,16384] {
            for at in [1,size/2,size-1] {
                let mut input=vec![22,3,1,(size>>8) as u8,size as u8];
                input.extend((0..size).map(|i|i as u8));
                input.extend([23,3,3,0,1,77]);
                let mut b=input.clone();
                b.extend([0;5]);
                assert_eq!(unsafe{part_tls(b.as_mut_ptr(),b.len(),input.len() as isize,at as c_long)},5);
                assert_eq!(&b[..5],&[22,3,1,(at>>8) as u8,at as u8]);
                let rem=size-at;
                assert_eq!(&b[5+at..10+at],&[22,3,1,(rem>>8) as u8,rem as u8]);
                assert_eq!(&b[5..5+at],&input[5..5+at]);
                assert_eq!(&b[10+at..],&input[5+at..]);
            }
        }
    }
    #[test]
    fn refusal_preserves_buffer() {
        for (len,cap,pos,kind) in [(7,12,0,22),(7,12,2,22),(7,12,-1,22),
            (7,11,1,22),(6,12,1,22),(7,12,1,23),(4,12,1,22),(-1,12,1,22),(7,6,1,22)] {
            let mut b=[kind,3,3,0,2,1,2,9,9,9,9,9];
            let old=b;
            assert_eq!(unsafe{part_tls(b.as_mut_ptr(),cap,len,pos)},0);
            assert_eq!(old,b);
        }
        assert_eq!(unsafe{part_tls(ptr::null_mut(),12,7,1)},0);
    }
}
