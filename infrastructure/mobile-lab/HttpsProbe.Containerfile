# #338 synthetic backend only; no default activation and no product Host.
# Build context must be a reviewed exact QA artifact + three fixed Python files,
# no repo checkout, credentials, private fixtures or normal backend artifacts.
FROM mcr.microsoft.com/dotnet/aspnet@sha256:a3d371612b0bae49b72f9d625332a439fc739366ac56a0a7702fc09591a13ac2 AS runtime
FROM docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
# Pin exact Noble accounts packages before run identity generation; fail if unavailable.
RUN apt-get update && apt-get install -y --no-install-recommends \
    login=1:4.13+dfsg1-4ubuntu3.4 passwd=1:4.13+dfsg1-4ubuntu3.4 \
    python3 python3-cryptography=41.0.7-4ubuntu0.4 libicu74 libssl3t64 libstdc++6 zlib1g tzdata \
    && rm -rf /var/lib/apt/lists/* \
    && test "$(dpkg-query -W -f='${Version}' python3-cryptography)" = 41.0.7-4ubuntu0.4 \
    && test "$(dpkg-query -W -f='${db:Status-Status}:${Version}' login)" = installed:1:4.13+dfsg1-4ubuntu3.4 \
    && test "$(dpkg-query -W -f='${db:Status-Status}:${Version}' passwd)" = installed:1:4.13+dfsg1-4ubuntu3.4 \
    && python3 -I -B -c 'import cryptography; assert cryptography.__version__ == "41.0.7"' \
    && printf '%s\n' 'QA pinned Noble shadow packages verified'
COPY --from=runtime /usr/share/dotnet /usr/share/dotnet
RUN test "$(/usr/share/dotnet/dotnet --list-runtimes)" = "$(printf 'Microsoft.AspNetCore.App 10.0.16 [/usr/share/dotnet/shared/Microsoft.AspNetCore.App]\nMicrosoft.NETCore.App 10.0.16 [/usr/share/dotnet/shared/Microsoft.NETCore.App]')" \
    && groupadd -g 1654 mobile && useradd -u 1654 -g 1654 -m mobile \
    && install -d -o 1654 -g 1654 -m 0700 /home/mobile/qa-private /run/craftos-mobile-qa \
    && install -d -o 0 -g 0 -m 0755 /app/https-probe /opt/mobile-qa
COPY publish/CraftOS.MobileLab.HttpsProbe.dll publish/CraftOS.MobileLab.HttpsProbe.deps.json publish/CraftOS.MobileLab.HttpsProbe.runtimeconfig.json /app/https-probe/
COPY tls_identity.py tls_channel.py tls_supervisor.py /opt/mobile-qa/
RUN chmod 0644 /app/https-probe/* /opt/mobile-qa/*.py
USER 1654:1654
ENTRYPOINT ["/usr/bin/sleep","3600"]
