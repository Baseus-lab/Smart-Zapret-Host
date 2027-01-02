// Inputs: successful service checks, total, completed controls, worst latency, veto.
fn score(ok:u32,total:u32,loads:u32,ms:u32,veto:bool)->u32 {
    if veto || total == 0 || ok>total || ok==0 {return 0}
    (70*ok/total + 20*loads.min(3)/3 + 10 - ms.min(5000)/500).min(100)
}
fn main(){
    let a:Vec<u32>=std::env::args().skip(1).map(|s|s.parse().unwrap()).collect();
    assert_eq!(a.len(),5);
    println!("{}",score(a[0],a[1],a[2],a[3],a[4]!=0));
}
#[test] fn checks(){
    assert_eq!(score(12,12,3,200,false),100);
    assert_eq!(score(12,12,3,200,true),0);
    assert_eq!(score(0,0,0,0,false),0);
    assert!(score(9,12,2,900,false)>score(6,12,2,900,false));
}
