# Round 2, implementation: decisions

Reviewer: Gemini (agy), conversation `778c0ba5-b769-43b2-b3b9-4b330fe63336`. 524 s, one run. Input 157,917 tokens (another 827,642 cached), output 72,699. Not priced
by the tool.

Result: 0 / 3 / 0 (blocking / should-fix / accepted risk). F1 to F12 of round 1: all fixed, says the reviewer.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| F1 For PostgreSQL a `--` comment also ends at a bare `\r`, so a COPY could hide behind one | TAKEN | The window already made `\r\n` of it; now the check itself is right as well, with two tests | `MergeSource.Ask.cs` |
| F2 A cancellation that is not from Stop gets out of the tools, with its message | TAKEN | Only a real Stop gets through | `DocumentTools.Query.cs` |
| F3 The permission for an own server did not look at its address | TAKEN | The address is part of the key | `Form1.Ai.cs` |

Refused although they only read, says the reviewer under question 3, and left that way: `.nodes()` on a table with its schema in front, `{ oj ... }`, CHANGETABLE and PREDICT. The window says why, and an alias helps
for the first.

The fixes (four lines) were read by no reviewer.

## Tried by hand

- SQL Server 2025 (LocalDB) and PostgreSQL 17.7 on this computer, each with a database made for it: 20 to 25 queries each, all as intended. Stop ends a query in 1.5 s, most of it the wait before Stop. This was
  before the fix of F1. The tests in the repo have only SQLite and the check in front of the other two.
- The whole chain in the real window with a scripted model, in a light and a dark skin: the question about the names, a query with a wrong column, *Let the chat correct it*, the table, and a
  chart without a second question. The log of the model has the names of the tables and columns, and no record.
- Not tried: a real model, and a database account that may only read.
