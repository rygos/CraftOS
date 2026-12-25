# Synthetic #338 volume metadata only. No listener, SDK, app or KVM.
FROM docker.io/library/ubuntu@sha256:2cdbdced2e493da98397988c0b9d4da21e8d4e4294a9bda51ee17d2df95e246a
RUN groupadd -g 1654 mobile && useradd -u 1654 -g 1654 -m mobile \
    && install -d -o 1654 -g 1654 -m 0700 /run/craftos-mobile-qa \
    && test "$(stat -c '%u:%g:%a' /run/craftos-mobile-qa)" = '1654:1654:700' \
    && test -z "$(ls -A /run/craftos-mobile-qa)"
USER 1654:1654
ENTRYPOINT ["/usr/bin/sleep","300"]
