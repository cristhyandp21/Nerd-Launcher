# Security policy

Nerd Launcher is pre-1.0 software; fixes target the latest supported release and development branch. No security certification or exhaustive audit is claimed.

## Report vulnerabilities privately
Use the repository's private vulnerability reporting feature if enabled: https://github.com/cristhyandp21/Nerd-Launcher/security/advisories/new. If it is unavailable, contact the repository owner privately through an established RN Team channel; do not post credentials, exploit details or personal logs in public issues. Include affected version, impact and reproducible steps with sensitive values redacted.

## Maintainer practices
- Use MFA, least privilege, reviews of code/build configuration and restricted release access.
- Keep private keys and service credentials out of source, CI logs and executables. The public Microsoft OAuth client ID is not a secret.
- Obtain dependencies from official sources and verify integrity; review pinned versions and upstream licenses.
- Do not claim a verified or signed build until the origin and signature are checked. Review the [signing policy](CODE_SIGNING.md).
- If a published artifact is compromised, stop its distribution, warn users, investigate, rotate affected credentials and coordinate with GitHub/SignPath as appropriate.

0.32.2 review candidate: automatic installation of launcher updates is suspended. Older binaries retain their original behavior. See [security review and release hold](SECURITY_0.32.2.md). Independent signing, complete audit and integration tests remain pending. This is not a penetration-test report.
