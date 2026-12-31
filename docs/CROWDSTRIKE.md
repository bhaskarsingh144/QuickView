# CrowdStrike / EDR notes (QuickView)

QuickView is an unsigned WinForms edge app built with `csc.exe` into `bin\`. **Do not disable or bypass CrowdStrike.** Authenticode signing plus a Program Files install is the durable fix.

## Allowlist targets

| Item | Why EDR may score it |
| --- | --- |
| `QuickView.exe` from repo `bin\` | Unsigned .NET Framework exe |
| Startup `QuickView.lnk` | Sign-in persistence (off by default) |
| `SendInput` | On-screen keyboard injects keys into the foreground app |
| `EmptyWorkingSet` | Memory Trim shrinks working sets |

## What this build changed

- Start with Windows defaults **off**. Runtime shortcuts use `IShellLink`, not `WScript.Shell`.
- Relaunch uses `Process.Start` of QuickView (`--wait-pid`) instead of hidden `cmd.exe`.
- Setup bats compile with `powershell -NoProfile -File` (no ExecutionPolicy Bypass). Installer Desktop/Start shortcuts may still use WScript.

## Expected local APIs

- `SendInput` for the in-app keyboard
- `EmptyWorkingSet` for Memory Trim
- `ShowWindow` restore after Win+D
