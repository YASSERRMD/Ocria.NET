# Contributing to Ocria.NET

Thank you for your interest in contributing to **Ocria.NET**.

## Engineering Standards

All contributions must satisfy the following baseline standards:

- **Target frameworks:** Preserve compatibility with both `net8.0` and `net10.0`.
- **Static analysis:** Nullable reference types enabled, `.NET` analyzers enabled (`latest-recommended`), warnings treated as errors, deterministic builds, and full XML documentation comments on all public APIs in `src/`.
- **Culture and types:** Use `CultureInfo.InvariantCulture` for machine-readable serialization and preserve original extracted text without silently mutating content. Use `decimal` rather than floating-point types if monetary values are ever handled by external consumers.
- **Explicit cancellation and limits:** All asynchronous APIs accept `CancellationToken` and enforce explicit `OcriaResourceLimits`.
- **Fail closed:** Reject malformed inputs, invalid options, missing artifacts, hash mismatches, and unsupported formats with typed `OcriaException` errors and structured `OcriaErrorCode` values.
- **No scope creep:** Do not introduce LLM dependencies, invoice-specific extraction rules, Python runtimes, cloud API calls, or references to `DocumentExtract.NET`.
- **Dependency management:** Declare exact versions in `Directory.Packages.props` and update `packages.lock.json` cleanly. Never introduce vulnerable packages or undocumented third-party licenses.

## Local Verification Gate

Run all checks locally before opening or updating a pull request:

```bash
dotnet restore Ocria.NET.sln --locked-mode
dotnet format Ocria.NET.sln --verify-no-changes --no-restore
dotnet build Ocria.NET.sln -c Release --no-restore
dotnet test Ocria.NET.sln -c Release --no-build
dotnet pack Ocria.NET.sln -c Release --no-build -o artifacts/packages
dotnet list Ocria.NET.sln package --vulnerable --include-transitive
git status --short
git diff --check
```

## Git and Pull Request Workflow

Follow [GIT_RULES.md](GIT_RULES.md) strictly. Every PR must:

- Target `main` from a dedicated `phase-NN-short-slug` or `fix/<short-slug>` branch.
- Include scope, commit SHAs, executed commands and actual results, compatibility impact, known limitations, licensing/security impact, and an acceptance checklist in the PR description.
- Pass all required CI checks and obtain review approval before merging with a full merge commit.

## Licensing and Notices

- Never commit model weights, private documents, or secrets.
- Update [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) whenever adding a new dependency or porting logic from an upstream repository.
