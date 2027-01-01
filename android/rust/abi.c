#include "packets.h"
#include <assert.h>
#include <string.h>
int main(void) {
    char b[24]={22,3,1,0,6,1,2,3,4,5,6,23,3,3};
    char expected[]={22,3,1,0,2,1,2,22,3,1,0,4,3,4,5,6,23,3,3};
    assert(part_tls(b,sizeof b,14,2)==5);
    assert(!memcmp(b,expected,sizeof expected));
    assert(part_tls(b+7,sizeof b-7,12,2)==5);
    assert(!memcmp(b+19,"\005\006\027\003\003",5));
    return 0;
}
