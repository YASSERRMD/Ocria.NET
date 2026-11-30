# Security Policy

## Reporting a Vulnerability

Please do not report security vulnerabilities in public GitHub issues.

Report security issues privately via GitHub Security Advisories for `YASSERRMD/Ocria.NET` or by contacting the repository owner directly (`YASSERRMD <arafath.yasser@gmail.com>`). Include reproduction details, affected versions or commit SHAs, and potential impact.

## Security Design Principles

Ocria.NET processes untrusted PDF and image inputs. All implementation phases enforce the following baseline controls:

1. **Bounded resource consumption:** Enforce explicit limits on input stream byte size, page count, decoded image pixel count, per-document timeout, and concurrent inference sessions (`OcriaResourceLimits`).
2. **Fail closed:** Corrupt files, malformed headers, unsupported formats, missing or tampered model artifacts, and incompatible manifests fail with typed `OcriaException` errors and structured `OcriaErrorCode` values.
3. **Offline inference by default:** No network calls during inference and no silent model downloads on parser or options construction. Model acquisition is explicit and SHA-256 verified against a pinned manifest.
4. **No document content in logs by default:** Structured diagnostics and exception messages must not emit extracted document text, file contents, or sensitive user paths by default.
5. **No shell interpolation:** Native libraries and optional development oracles must never be invoked via shell string interpolation.
6. **Least-privilege CI:** GitHub Actions workflows pin third-party actions to full commit SHAs, restrict `GITHUB_TOKEN` permissions to read-only by default, scan dependencies for known vulnerabilities, and prohibit committing secrets, private documents, or model weights.
