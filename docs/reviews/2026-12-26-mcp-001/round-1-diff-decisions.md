# MCP-001, diff review round 1 (2026-12-26)

Reviewer: in-session Anthropic subagent, correctness only. 431 s, 168,118 tokens, 11 findings (1 high, 4 medium, 6 low),
reproduced on a copy with ModelContextProtocol 2.5.0.

| # | Severity | Finding | Decision |
|---|---|---|---|
| 1 | High | A long description or a crafted tool name hides the arguments in the approval dialog or fakes them; invisible characters in the arguments are not shown | Taken: server, tool, description and arguments each have a fixed place, and characters that cannot be seen appear as `\uXXXX`. Test, and checked in the app with a hostile tool |
| 2 | Medium | Server processes keep running after Woord closes | Taken: Woord starts and stops them itself, also those still connecting, tests |
| 3 | Medium | The program is looked for in the current folder first, which can be the folder of a downloaded document | Taken: the user's profile folder is the working folder, test |
| 4 | Medium | A program and an argument with spaces, both in quotes, do not start | Taken: the command goes to `cmd` exactly as typed, test |
| 5 | Medium | A web server that was restarted can stay unreachable until Woord closes | Taken: a failed call drops the connection and the next question connects again, test |
| 6 | Low | `&` gets lost for `.cmd` programs | Taken: works between quotes, test; without quotes the settings screen says so |
| 7 | Low | `\"` in an argument is damaged | Taken, test |
| 8 | Low | A lone `"` passes as a command | Taken, test |
| 9 | Low | Changing a server during Test leaves "Connecting..." on screen | Taken |
| 10 | Low | `&` disappears from names in the approval dialog | Taken |
| 11 | Low | Stop while connecting can take 5 seconds | Taken: 2 seconds at most |

## Fixed after the last review

All of the above; no reviewer has read these fixes. The largest is `McpConnection`, which starts the process instead of the
SDK. No real npm, uvx or docker server has been tried, only a test server (as a command and on the web).
