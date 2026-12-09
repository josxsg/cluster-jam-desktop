# Windows 11 installer acceptance

Acceptance reported by the repository owner on **2026-12-09** after testing on a
separate physical Windows 11 PC. These results are user-reported; the development
agent did not inspect or control that PC.

The package supplied for this test was `0.1.0-ci.31.1`, from `main` commit
`1ab8bf3353cacb02481ccc9a0e56d73856eb19ab`, built by GitHub Actions run
`48399091975`. It contains a self-contained win-x64 application and is unsigned.
Its installer SHA-256 was checked on the development machine against the CI
manifest before packaging it for transfer:

```text
8313a780ec155ff425901b057d248439aeef260eff02cdc1e262b748608aea51
```

| Check | Reported result |
| --- | --- |
| Operating system | Windows 11; exact build and processor architecture not supplied |
| `dotnet --list-runtimes` before installation | PowerShell returned CommandNotFoundException; dotnet was unavailable through PATH |
| Installation | Completed successfully |
| Runtime dependency prompt | No .NET installation was requested |
| First launch | Application opened and displayed the login screen |
| Close and reopen | Successful |
| Uninstallation | Completed successfully |
| Windows reputation warning | Windows initially displayed a protection warning; the user subsequently proceeded and installation completed |

The reported functional acceptance passed for fresh installation, startup,
reopening and uninstallation on this PC without a runtime installation request.
The absence of `dotnet` from PATH is not an exhaustive inventory of every possible
runtime location. Target-PC hash verification, exact Windows build/architecture,
elevation prompts and shortcut removal were not explicitly reported and are not
claimed as independently verified here.

This test did not validate login against the backend. Displaying the login screen
was the startup acceptance criterion; the neutral localhost gateway configuration
does not configure a remote backend. Upgrade/version registration, payload hashes
and shortcut/uninstaller cleanup have separate automated CI evidence; a manual
upgrade on this PC was not reported.

The reputation warning is consistent with distributing an unsigned installer with
limited reputation. It is separate from runtime resolution and does not by itself
establish a malware verdict or guarantee file safety. This record does not
recommend bypassing Windows protections. Code signing remains a separate release
decision; signing alone does not guarantee that reputation warnings disappear.

Release activation still requires the protected `desktop-release` environment,
the intended PR/check/review protection of `main`, and explicit activation of
`DESKTOP_RELEASE_ENABLED`. None of those settings are activated by this record.
