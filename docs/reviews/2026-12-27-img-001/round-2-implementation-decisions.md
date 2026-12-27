# Round 2, implementation: decisions

Reviewer: Gemini (agy), `gemini-4-neon-high`, conversation `b4250a93-666d-41f5-87a5-2a4ffe4d35cc`. 605 s, one run, 1531 steps. Input 296,549 tokens
(another 4,134,400 cached), output 73,062. Not priced by the tool.

Result: 2 / 3 / 0 (blocking / should-fix / accepted risk). Of round 1: all fixed.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 Inserting a picture replaces the theme of the document, and Undo does not bring it back | TAKEN | `InsertDocumentContent` copies the theme of the source (`Document.cs:3111`). The picture now goes straight into the document. Charts are not affected: their source is a piece of the document itself | `DocumentTools.Images.cs`, test `Keeps_the_theme_of_the_document` |
| 2 A provider that Woord does not have, typed in the settings file: its key ends up in the box for Google | TAKEN | Only by editing the file, but it is a key and the fix is one condition | `ImageSettingsForm.cs`, test `A_key_stays_with_its_provider` |
| 3 `Bad Request: {` in the answer of a provider cuts off the message | TAKEN | LLMTornado puts `. Request: {` after the answer; only that is cut off now. Also a test with a key that is long enough to be blanked out | `AiClient.cs`, test `Keeps_what_was_said_and_blanks_out_the_key` |
| 4 Wrong size on a landscape page and in columns of equal width | TAKEN | Measured against the layout: the API gives the paper upright (2550x3300 for a page of 3300x2550), and 1201 for a column of 901. Charts had the same fault since CHART-002 and are fixed along with it | `DocumentTools.cs` `TextSize`, tests for both |
| 5 An error halfway says that nothing changed; stopping from outside counts as the choice of the user | TAKEN in part | The token is checked first. The text now tells the model to read the document. Not rolled back: no case is known in which it fails there, and Undo works | `DocumentTools.Images.cs`, test `Stopped_from_outside_is_not_the_choice_of_the_user` |

Assumptions without a test: what OpenAI and xAI accept and send back (Martin tried Google by hand after this review, and it worked), a timeout of 600 seconds, and a window that is open for
minutes while the chat waits.

The fixes of this round were not read by a reviewer.
