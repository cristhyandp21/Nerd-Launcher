# Code signing policy

**Status: proposed — Foundation request declined; signing not enabled.** Current public binaries are unsigned.

RN Team may reapply for free code signing after wider adoption through [SignPath.io](https://about.signpath.io/) and [SignPath Foundation](https://signpath.org/). We will add the Foundation's required attribution to the home and download pages only after approval. We do not claim a certificate, endorsement or existing signing service.

## Proposed roles

- Maintainer / author: [cristhyandp21](https://github.com/cristhyandp21), repository owner.
- Reviewer: repository owner or an explicitly appointed trusted RN Team maintainer, reviewing changes including workflow, dependency and build scripts. Additional individuals have not yet been appointed for this policy.
- Release approver: repository owner, or a documented trusted maintainer explicitly appointed before signing. Manual approval for each release is required. If SignPath requires separation of submitter/approver or additional reviewers, configure the roles accordingly before enabling signing.
- All participants must enable MFA on both GitHub and SignPath. Actual MFA status and team acceptance are not attested here.

## Proposed process

1. Review source, assets, dependencies, and workflow changes before merging.
2. Build from the reviewed commit on GitHub-hosted Windows CI. Do not sign a locally supplied EXE or an opaque third-party binary.
3. Upload the unsigned project executable as a workflow artifact and submit it to SignPath using origin verification and an approved project/artifact configuration.
4. Verify product name Nerd Launcher, matching version metadata, approved origin and SHA-256; a designated approver manually approves the signing request.
5. Verify the returned Authenticode signature and certificate chain; package only the verified output, publish the release and check the public download.
6. Never publish credentials, bypass origin verification, sign another project's executable, or sign on every push automatically. Revoke/report suspected compromise and cooperate with investigations.

Older GitHub updaters verify the SHA-256 provided by GitHub and the executable's version metadata, but not an independent publisher signature. In the 0.32.2 review candidate, executable update installation is suspended. Before distributing signed updates, add publisher/signature validation and test the full update/rollback flow. Release publishing requires explicit maintainer authorization.

[Privacy policy](PRIVACY.md) · [Security](SECURITY.md) · [Foundation terms](https://signpath.org/terms)
