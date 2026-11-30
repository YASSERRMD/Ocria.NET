# Ocria.NET Benchmarks

## Status

**No performance or accuracy benchmarks have been executed in Phase 01 (Foundation).**

Inference, PDF/image ingestion, and reference parity harnesses are not yet implemented. Estimates must never be recorded as benchmark measurements.

## Measurement Policy

Performance and accuracy benchmarks run separately from functional pull-request CI and must record complete provenance before any numbers are published:

### Required Environment Metadata

- **Hardware:** CPU model, physical/logical core count, RAM capacity, and accelerator (if any; CPU deterministic baseline first)
- **Operating System & RID:** Exact OS version and runtime identifier (for example, `win-x64`, `linux-x64`, `osx-arm64`)
- **Runtime:** `.NET` SDK and runtime versions (`dotnet --info`), ONNX Runtime version
- **Model Provenance:** Pinned upstream repository commit SHA, manifest version, artifact SHA-256 hashes, quantization/precision
- **Execution Configuration:** `IntraOpNumThreads`, `InterOpNumThreads`, `DeterministicCpuExecution`, concurrency level, warm vs. cold session state

### Required Metrics

- **Corpus:** Licensed fixture set identifier, language/script breakdown, page count, sample count, scanned vs. digital breakdown
- **Accuracy:** Character Error Rate (CER), Word Error Rate (WER), reading order parity, and table cell/structure parity against pinned LiteParse reference
- **Latency:** Cold startup latency, per-page and per-document `p50`, `p95`, and `p99` latencies
- **Memory:** Peak working set and managed heap allocations per document

## Recorded Benchmark Runs

| Date | Commit SHA | Platform / RID | Model Revision | Corpus | Notes |
| --- | --- | --- | --- | --- | --- |
| *(none yet)* | — | — | — | — | Pending Phases 04–08 implementation |
