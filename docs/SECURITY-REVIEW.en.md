# Security and SAST Review

**Languages:** English | [Español](SECURITY-REVIEW.es.md) | [Français](SECURITY-REVIEW.fr.md) | [Italiano](SECURITY-REVIEW.md)

## Scope

SAST analysis evaluates production source code only. Test projects and test fixtures under
`src/Tests/` are excluded from vulnerability findings and severity assessment.

## Findings

| # | Severity | File | Lines | Vulnerability | Confidence |
|---|----------|------|-------|---------------|------------|
| 1 | 🟠 HIGH | src/Windows/WindowsRegistration.cs | 18-21, 62-67, 174-217 | The executable was started as SYSTEM or a startup task from a user-writable location. | 8/10 |
| 2 | 🟡 MEDIUM | src/Tracking/TrackingWorker.cs | 288-312, 206-285 | Upstream UDP/TCP responses were not correlated to DNS transaction ID/question or validated before forwarding. | 9/10 |

## Applied fixes

1. Installation copies the application directory to
   `C:\Program Files\ParentalControl` before service or startup-task registration.
2. UDP forwarding uses a connected, per-query UDP socket. Responses are accepted only after
   transaction-ID and question validation; invalid responses produce DNS SERVFAIL.
3. TCP forwarding validates upstream responses before returning them to local clients.
4. DNS tests cover matching/mismatched IDs, mismatched questions and SERVFAIL.
   Tests are not SAST findings and do not replace manual security review.

## Residual recommendations

- Run only from an installation directory protected from standard-user writes.
- Prefer authenticated DNS upstream transport, such as DNS-over-TLS/HTTPS.
- Block direct public DoH and fallback UDP/53 paths through managed policy.
- Repeat SAST after installer or DNS listener changes.
