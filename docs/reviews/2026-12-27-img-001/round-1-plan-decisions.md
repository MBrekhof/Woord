# Round 1, plan: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `5cc0572f-3c9d-4859-b2c2-bd05e7c3cdde`. 530 s, one run, 1352 steps. Input 166,868 tokens
(another 2,079,600 cached), output 61,224. Not priced by the tool.

Result: 3 / 7 / 0 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 The window stays open when the chat is stopped from outside (Windows shuts down); the editor may be gone afterwards | TAKEN | `Form1.OnFormClosing` does call `chat?.Stop()`. The token goes along to the window, which closes; after the window the token and the editor are checked | Plan, changes after round 1 |
| 2 A paragraph kept while the window is open may be gone | TAKEN | A text command of DevExpress can finish in the meantime. The place is looked up again | same |
| 3 The key in an exception: the inner one, a match in the request part, a message that repeats the key | TAKEN | Checked in `AiClient.Readable`: the inner exception does hold it. Request part off first, no inner exception, the key itself blanked out | same |
| 4 The box for the key is not masked | TAKEN | Left out of the plan | same |
| 5 No boundary for unexpected exceptions, and no way to say that no model is set up | TAKEN | `IncludeDetailedErrors` does send the message. An `ImageException` holds what may pass, everything else becomes a fixed text | same |
| 6 A long description hides its end | TAKEN | The box has several lines and a scroll bar, and the number of characters is above it | same |
| 7 Editing during Make, Stop and Again with a late answer, a key while the window opens | TAKEN | Each request has its own token and changes nothing once another has started; the description is taken before the request | same |
| 8 A timeout looks like Stop | TAKEN | Only a cancellation by the user is one | same |
| 9 `gemini-3-pro-image` may be refused | TAKEN in part | It is not: `IsNativeImageModel` takes every `gemini-` name with `image` in it (decompiled and measured). The test over all models in the list comes in, because the list will change | same |
| 10 Shared code could change the charts | TAKEN | The text of the message, making the paragraph inside `Change`, and the size of a chart stay as they are | same |
