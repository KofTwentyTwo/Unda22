# Native harness threat model

Reviewed 16 December 2026. The project is Internal and private. Public OpenSSF badge enrollment is outside this stage. Reassess before public distribution or within 90 days.

| Boundary | Failure | Control and remaining risk |
| --- | --- | --- |
| Build tools and source | Tool substitution or compromised checkout | Use a reviewed checkout, verify the pinned CMake digest and use the specified Visual Studio toolset. Keep generated output out of source control. |
| CLI to DLL | Wrong binary, stale ABI or substituted code | Run the executable beside its matching library from a trusted directory. Reject mismatched ABI versions. Version checks cannot authenticate a library. Signed distribution is tracked in [issue 24](https://git.kof22.com/KofTwentyTwo/Unda22/issues/24). |
| Caller to render buffer | Out-of-bounds writes or shared-state races | Check handle, pointer and capacity before writing. Divide capacity by channel count before comparing sizes. Serialize calls per handle. A caller must supply truthful capacities and valid live storage. |
| Process output | Leakage of personal data | Return fixed test result fields or generated PCM. The manifest includes seed, build digests and measurements. No user audio, account, telemetry or network service participates in a render. |
| Windows output | Audio escapes to speakers when headphones disconnect | Bind one device ID, pause on route loss and require explicit Play. Observe the Windows mix separately and keep endpoint identifiers out of logs. A physical driver can reroute internally without a Windows endpoint change. |
| Producer to endpoint | Reusing unread samples or unbounded recovery | Use a fixed single-producer ring. Advance only after successful submission. Silence shortages and join both workers on shutdown. |
| Private listening export | Overwrite, partial output or disk exhaustion | Use a trusted writable folder and local tools. Check free space, stage beside the target, verify decoded samples and move the completed files without overwriting. A crash between moves can leave a lone manifest. |
| Developer codecs | Executable substitution | Use a trusted PATH and inspect the hashes reported in the manifest. Tool hashes identify a run but cannot authenticate a tool. The player does not load these tools. |

Update this model when adding device access, file output, persistence, distribution or inference. Report suspected defects through [the private channel](../../SECURITY.md).
