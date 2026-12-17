/* Mounted read-only for a CI run. The runtime image has no shell or coreutils. */
#include <unistd.h>

int main(void)
{
    return getuid() == 1654 && geteuid() == 1654 &&
           getgid() == 1654 && getegid() == 1654 ? 0 : 1;
}
