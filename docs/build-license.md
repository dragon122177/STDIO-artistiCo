# Dependency compatibility and license policy

Version 0.5.4 restores ImageSharp 3.1.12, exactly matching the supplied original executable. The original NuGet package is unmodified. Its Six Labors Split License applies; this baseline is intended for local noncommercial use. No 3.2.x license enforcement is altered or bypassed.

ImageSharp 3.1.12 has known security advisories. Retain SafeImage's decoder allowlist and metadata restrictions, but use only trusted local images. The restore audit remains enabled and warnings are reported. This is a validation artifact, not a new public release. A maintained replacement or a properly licensed upgrade is required before wider distribution.

For future upgrades to 3.2.x or later, obtain and configure the official license key as documented at https://docs-v3.sixlabors.com/articles/imagesharp/index.html.
Never store a private build license in source control.
