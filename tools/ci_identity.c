/* Mounted read-only for a CI run. The runtime image has no shell or coreutils. */
#include <stdio.h>
#include <unistd.h>

int main(void)
{
    if (getuid() != 1654 || geteuid() != 1654 ||
        getgid() != 1654 || getegid() != 1654)
        return 1;

    /* Diagnostic-only overlay: fixed access(2) observations under the real
       verified runtime UID/GID. No contents, paths or errno are printed.
       The original identity predicate and result remain unchanged. */
    printf("BUNDLE_IDENTITY_ACCESS host_dir=%d host_dll=%d migrator_dir=%d migrator_dll=%d\n",
           access("/app/host", X_OK) == 0,
           access("/app/host/CraftOS.Host.dll", R_OK) == 0,
           access("/app/migrator", X_OK) == 0,
           access("/app/migrator/CraftOS.Host.Migrator.dll", R_OK) == 0);
    return 0;
}
