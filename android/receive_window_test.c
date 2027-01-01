#include "receive_window.h"
#include <assert.h>
#include <stdio.h>
int main(void) {
    unsigned c[9]={0}, gap=0;
    uint32_t first=0,last=0;
    unsigned times[] = {0,999,1000,2999,3000,4999,5000,9700};
    for (unsigned i=0;i<8;i++) {
        uint32_t start=UINT32_MAX-400;
        smart_receive_window(0,0,start-8000,&first,&last,&gap,c);
        smart_receive_window(0,60000,start,&first,&last,&gap,c);
        smart_receive_window(60000,5536,start+times[i],&first,&last,&gap,c);
        smart_receive_window(65536,1,start+90000,&first,&last,&gap,c);
    }
    for(unsigned i=0;i<4;i++) assert(c[i]==2);
    assert(c[4]==6);
    smart_receive_window(0,65536,11,&first,&last,&gap,c);
    assert(c[0]==3 && c[4]==6);
    for (unsigned i=0;i<64;i++)
        smart_receive_window(1024*i,1024,i*100,&first,&last,&gap,c);
    assert(c[3]==3 && c[4]==6);
    assert(c[5]==9 && c[8]==1);
    smart_receive_window(0,20000,100,&first,&last,&gap,c);
    smart_receive_window(20000,20000,3100,&first,&last,&gap,c);
    smart_receive_window(40000,10000,3510,&first,&last,&gap,c);
    smart_receive_window(50000,15536,5510,&first,&last,&gap,c);
    assert(gap==5000 && c[5]==10 && c[3]==4);
    puts("A36 receive window boundaries, wrap, zero, duplicates and gaps passed");
}
