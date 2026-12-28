# Round 1, plan: decisions

Reviewer: Gemini (agy), conversation `80a7b93c-d153-4836-9bc9-c2a341202d71`. 500 s, one run. Input 181,746 tokens (another 2,351,091 cached),
output 58,740. Not priced by the tool.

Result: 5 / 5 / 1 (blocking / should-fix / accepted risk).

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| 1 A limit on size that trusts the length in the answer, and a small file with very many pixels | TAKEN | Counted while reading; the number of pixels is looked at before unpacking | `Openverse.Get`, `Draw` |
| 2 Wikimedia refuses a program that does not say who to contact | REJECTED, measured | A photo of 4000 by 6000 pixels came in with only a name and version. The name is a general one, so that nothing about Martin or the project goes out | `Openverse` |
| 3 Redirects over http, cookies, thumbnails of other sites | TAKEN | Every step is checked before it goes out | `Openverse.Get`, `Read` |
| 4 Links that are no web address | TAKEN | Only http and https; otherwise there is no link | `Openverse.Read` |
| 5 EXIF, transparency, 16 bits, CMYK, animated PNG | TAKEN-DIFFERENTLY | One rule instead of a list: a normal upright JPEG stays, everything else is drawn again. CMYK and animated PNG are not tested | `Openverse.Prepare` |
| 6 A protected document, and a header, before the window opens | TAKEN | | `PhotoProblem` |
| 7 The credit line: resized, no title, public domain, line ends, characters that turn the text | TAKEN in part | No isolating characters around Arabic or Hebrew: they would be in the document and could show as boxes | `Photo.Credit`, `OneLine` |
| 8 A narrow cell, links at the end of a cell, font size after the links, an empty list item with tracking | TAKEN in part | The width of a cell stays as with the pictures of the chat: Word makes the cell wider. The empty list item is fixed for charts and tables as well | `InsertPhoto`, `OwnParagraph` |
| 9 Thumbnails: memory, order, closing halfway; an error while inserting | TAKEN in part | No updates in batches: 20 at a time is nothing | `PhotoForm` |
| 10 An empty search, the limit, More | TAKEN | An error keeps the photos | `PhotoForm.Run` |
| 11 10 searches a day | ACCEPTED-RISK | A question for Martin: a free key or not | |

Found while building: `Hyperlinks.Create` gives back the last link of the document instead of the new one, so an existing link would have got the address of the
photo. And, by hand: Openverse often has no thumbnail for photos of Wikimedia.
