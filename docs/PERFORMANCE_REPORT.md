# Phase 03 performance observations

Windows x64, .NET SDK 10.0.405, Release build, 125% display scaling. The following are individual observations on the development machine. Other build activity ran during the scale suite. Timings will vary.

## Portable single-file EXE

The isolated verification launch reached the rendered window in 835 ms. After activation by a second instance and a six-second settling period, the working set was 132.63 MiB, private memory 75.41 MiB and managed heap 8.36 MiB. Windows reported no measurable CPU time increase over the following 15 seconds. This is one idle sample with no pending alerts. It does not establish a cold-boot time or a guaranteed CPU bound.

## WPF scale suite

Each fixture used one list. Times are milliseconds. Layout includes loading, projection and reaching dispatcher idle. The suite checks the last editor, search count and persistence of a 100-task subtree move.

| Tasks | SQLite read | Projection | Layout | Search | Toggle and flush | Initial editors |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 100 | 1.66 | 3.42 | 279 | 2.35 | 21.19 | 16 |
| 1,000 | 6.96 | 0.70 | 139 | 0.84 | 13.47 | 16 |
| 10,000 | 162.38 | 33.53 | 387 | 8.65 | 13.02 | 16 |
| 50,000 | 349.23 | 19.72 | 487 | 9.16 | 11.69 | 16 |

All ten scale checks passed, including 80 editing cycles and binding diagnostics. Models remain resident in memory. The 50,000-task run reached 242.5 MiB working set. The original 80 MB working-set goal remains open.

Run the [development commands](../CONTRIBUTING.md#test-a-change) for the scale suite. Use `./scripts/measure.ps1 -Exe ./artifacts/release/Taskly-1.1.0-win-x64/Taskly.exe -Idle 15 -Settle 6 -Activation -Verify` to repeat the idle sample.
