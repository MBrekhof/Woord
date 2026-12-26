# AI-001, diff review round 1 (2026-12-26)

Reviewer: in-session Anthropic subagent, correctness only. 1085 s, 332,814 tokens, 18 findings (5 high, 7 medium,
6 low), nearly all reproduced on copies of the source files with DevExpress 26.2.3 and LLMTornado 3.8.87. No real
provider was contacted.

| # | Severity | Finding | Decision |
|---|---|---|---|
| 1 | High | With merge data chosen, an edit updates every field, and then deletes the wrong characters; it can also load a picture from the web | Taken: only the new field is updated, test |
| 2 | High | Blank text from the model crashes the chat | Taken, test and checked in the app |
| 3 | High | A heading or list in place of a whole link lands in the middle of other text | Taken, test |
| 4 | High, refusal unverified | Google takes one type per parameter, `after` had two | Taken, test on every tool |
| 5 | High, refusal unverified | An empty answer makes every next request invalid | Taken in `AiClient.Prepare`, so blank text before a tool call is covered too, tests |
| 6 | Medium | Line ends at the edge of new text are dropped and paragraphs are glued together | Taken, own fix that covers all three cases, tests |
| 7 | Medium | Spaces around text with Markdown disappear | Taken, tests |
| 8 | Medium | Markdown escapes stay behind as backslashes | Taken, own fix that keeps the formatting of the old text, test |
| 9 | Medium | A broken-off answer looks complete | Taken: an answer without a closing reason is an error, test. The token limit and a provider's filter get a line in the chat |
| 10 | Medium | Of several selections only the last one counts | Taken: all are read, replacing is refused, test |
| 11 | Medium | Opening another document during an answer sends the edit to that one | Taken: opening stops the answer, checked in the app |
| 12 | Medium | With tracked changes the model reads deleted text | Taken, test |
| 13 | Low | Shift+Enter reads as a line end but cannot be found | Taken, test |
| 14 | Low | Footnote text is read inside the paragraph and cannot be found | AI-002 |
| 15 | Low | `2. Overview` in place of a heading becomes a list | Taken, test |
| 16 | Low | A tool call with empty arguments shows a parser error | AI-002 |
| 17 | Low | An HTTP error without a body shows an empty line | Taken |
| 18 | Low, consequence unverified | Two tool results go to Google as two messages | AI-002 |

## Fixed after the last review

All of the above; no reviewer has read these fixes as they are now. The 21 new test cases that cover them fail on the
reviewed code and pass on this one. Tests: 127 passed, 0 failed. Chat, blank and broken-off answers, an edit, and opening
another document during an answer were checked in the running app against a scripted model, in a light and a dark theme.
