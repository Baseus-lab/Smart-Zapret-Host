#include "hello.h"
#include <assert.h>
#include <string.h>
int main(void) {
    unsigned char h[1800]={22,3,1,7,2,1};
    for(size_t n=1;n<1799;n++) assert(smart_wait(h,n,16384,443));
    assert(!smart_wait(h,1799,16384,443));
    assert(!smart_wait(h,1800,16384,443));
    assert(!smart_wait(h,1300,1400,443));
    assert(!smart_wait(h,1300,16384,80));
    h[5]=2;
    assert(!smart_wait(h,1300,16384,443));
    h[0]=23;
    assert(!smart_wait(h,1300,16384,443));
    const char *names[]={"r2---sn-123.googlevideo.com","rr1.GOOGLEVIDEO.COM","redirector.googlevideo.com","notgooglevideo.com","googlevideo.com.example","x"};
    for (int i=0;i<6;i++) assert(smart_video_host(names[i],strlen(names[i]))==(i<2));
    return 0;
}
