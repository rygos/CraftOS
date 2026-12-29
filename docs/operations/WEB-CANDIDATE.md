# Static Web candidate validation (build-side, #411)

The existing Web CI artifact is still `craftos-web-<40-hex-revision>.tar.gz` with
`BUILD-INFO.txt` and `SHA256SUMS`. Packaging through
`bash tools/ci_bundle.sh web <output-dir>` now validates the privately staged
archive **before** moving it into the output directory and writing the existing
candidate metadata. Backend OCI and Flutter packaging are unchanged.

`python3 tools/web_candidate.py <archive> <expected-full-revision>` is a
build-side check only. It never extracts files, executes asset content, starts
an engine or changes any installed system. Python is already available in the
build environment, not a new host installer dependency.

The current archive uses deterministic GNU tar USTAR format (no PAX/GNU
extension records), sorted paths, commit timestamp, uid/gid 0 and gzip without
source name/timestamp. Only canonical relative ASCII member paths rooted at
`./`, normal regular files/zero-length directories, explicit parents, unique
paths and fixed public files plus `assets/` are supported. The root index must
contain the application root, at least one local JavaScript module and one CSS
stylesheet; all such index references resolve to nonempty assets in the same
archive. The allowlist and test fixtures must be consciously updated when the
public Web layout changes.

Compressed archive size is at most 128 MiB; expanded stream 256 MiB;
individual file 64 MiB, index 128 KiB and member count 4096.
The validator reads bounded chunks and checks exact tar termination and zero
padding. Symlinks, hardlinks, special files, unsupported layout and malformed
archives fail before the candidate is published by the build step.

This is layout and structural validation for a trusted build workspace, not a
claim that HTML/JavaScript is safe, a comprehensive offline dependency scan,
signature verification, or protection against a hostile concurrent writer.
The independent expected revision/digest, full releases, approved
runtime deployment and HTTPS/authorization/backup tests remain separate gates.
Do not treat this candidate verification as production installation approval.

Run the synthetic regression tests with
`python3 -B -m unittest discover -s tests/project -p test_web_candidate.py -v`.
They exercise the actual GNU tar writer and actual Web candidate bundler on
an isolated synthetic dist; the genuine Vite-produced artifact must still
pass the existing Web CI job.
