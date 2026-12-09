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
| 3 | 🟠 HIGH | src/Management/TaskSchedulerService.cs | 33-116 | The UI created the SYSTEM startup task directly with `schtasks`, pointing to the executable in the folder it was launched from (or to the UI itself), bypassing the protected deployment of finding 1. | 8/10 |
| 4 | 🟡 MEDIUM | src/Windows/ProcessRunner.cs, src/Management/SystemTools.cs | 20-48, 7-21 | `netsh`, `sc`, `schtasks`, `powershell`, `icacls` and `ipconfig` were started by bare name: Windows also searches the application and working directories (CWE-427), so an elevated run from a download folder could execute a planted binary. | 7/10 |
| 5 | 🟡 MEDIUM | src/Tracking/TrackingWorker.cs | 90-107, 308-560 | Local DNS proxy denial of service: a TCP client closing in the middle of a message caused an endless CPU loop; UDP queries were served one at a time without an upstream timeout, so a single lost upstream reply stalled every name resolution of the PC. | 9/10 |
| 6 | 🟢 LOW | src/UI.WPF/MainViewModel.cs | 957-966 | The CSV export wrote domain names taken from DNS queries without neutralizing spreadsheet formulas (CSV injection, CWE-1236). | 8/10 |
| 7 | 🟢 LOW | src/Windows/FirewallBlocker.cs | 13-43 | Rule names read from the legacy state file under ProgramData reached `netsh` without filtering quotes (argument injection). | 6/10 |

## Applied fixes

1. Installation copies the application directory to
   `C:\Program Files\ParentalControl` before service or startup-task registration.
2. UDP forwarding uses a connected, per-query UDP socket. Responses are accepted only after
   transaction-ID and question validation; invalid responses produce DNS SERVFAIL.
3. TCP forwarding validates upstream responses before returning them to local clients.
4. DNS tests cover matching/mismatched IDs, mismatched questions and SERVFAIL.
   Tests are not SAST findings and do not replace manual security review.
5. The UI installs and removes the task by running `ParentalControl.exe --install-task` and
   `--uninstall-task` with UAC elevation, so the protected deployment always applies; the UI never
   schedules its own executable.
6. System tools are always started from `%SystemRoot%\System32` through `SystemTools.Resolve`;
   standard output and error are drained concurrently.
7. TCP reads use `ReceiveExactlyAsync` and a per-connection timeout; every UDP query is handled
   independently with an upstream timeout that returns SERVFAIL; unexpected errors no longer stop
   the listener.
8. CSV values starting with `=`, `+`, `-`, `@`, tab or carriage return are prefixed with `'`.
9. Only rule names with the application prefix and without quotes are passed to `netsh`.

## Residual recommendations

- Run only from an installation directory protected from standard-user writes.
- Prefer authenticated DNS upstream transport, such as DNS-over-TLS/HTTPS.
- Block direct public DoH and fallback UDP/53 paths through managed policy.
- Repeat SAST after installer or DNS listener changes.
