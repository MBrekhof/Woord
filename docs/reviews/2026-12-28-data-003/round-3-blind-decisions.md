# Round 3, blind: decisions

Reviewer: an in-session Anthropic subagent on the model of the session, without the earlier outputs. 239 s, 13 tool calls, 161,950 tokens (the tool gives no split). It read commit f6a15f4, so this
round ran after the push instead of before it.

Result: 0 / 2 / 4 (blocking / should-fix / accepted risk). No leak found. It found two faults that the earlier rounds missed: H1 and H2.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| H1 A time that is stored in the year 1 becomes empty | TAKEN | Only midnight on that day means never filled in. With a test | `XafApi.Records.Settle` |
| H2 An entity with an accent in its name cannot be read when the server sends pages | TAKEN | The path of the link is compared as it reads. With a test | `XafApi.ReadAsync` |
| H3 A text with half an emoji gives a message of .NET | TAKEN | Now the message for an answer that Woord cannot read, without the name of the field. With tests | `XafApi.ReadAsync`, `Reason` |
| H4 The host of a redirect and the text of a connection error are not checked for a secret | TAKEN | Both are. The host has a test, the connection error has none | `XafApi.Send` |
| H5 A number such as `1.26e-27` loses digits | ACCEPTED-RISK | No amount or measure in an XAF application is that small | |
| H6 An older Woord takes the settings for damaged once a source of this kind is in them | ACCEPTED-RISK | Known from round 1. Upgrade the installed copy before saving such a source | `SESSION_HANDOFF.md` |

**Fixed after the last review**, read by no reviewer: H1 to H4, about 10 lines.
