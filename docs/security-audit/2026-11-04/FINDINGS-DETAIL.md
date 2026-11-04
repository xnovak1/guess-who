# Findings detail: guess-who run-1

This file holds the full reproduction for each **confirmed** finding rated medium or higher.

**This run has no confirmed findings.** The run was source-only: there is no OS-enforced sandbox, no .NET SDK and no frontend dependencies in the audit environment. Without them, no candidate could get the bounded local observed result that `confirmed` requires. Every surviving candidate is therefore recorded as `needs_validation` in [NEEDS-VALIDATION.md](NEEDS-VALIDATION.md). Each one comes with a bounded xUnit/WebApplicationFactory plan that would confirm or refute it once the tests can run.
