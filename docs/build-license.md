# Six Labors build license

ImageSharp 3.2.0 and later enforce their existing license terms at build time.
VCVH Studio Art uses the security-maintained 3.2.1 line.

If eligible, request a community license at https://licensing.sixlabors.com/.
Use these exact assembly names (case-sensitive, no extension):
- VCVH.Core
- VCVH.Core.Tests

For a local build, place the issued sixlabors.lic file unchanged at the repository root. It is ignored by Git.
For CI, open Settings > Secrets and variables > Actions > New repository secret.
Name: SIXLABORS_LICENSE_KEY
Value: the complete issued license string, unchanged.
The workflow maps the secret to the official MSBuild property. Do not share the
license in chat, commit an unrestricted key, or include it in the distribution.
Once configured, re-run Native checks. A valid key is required to pass.
If ineligible for a community license, obtain the applicable commercial license.

Official configuration:
https://docs-v3.sixlabors.com/articles/imagesharp/index.html
