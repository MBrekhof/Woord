# Round 2, implementation: decisions

Reviewer: Gemini (agy), conversation `40a3ab90-a6db-410a-8e59-b3043fcc03f6`. 712 s, one run. Input 241,563 tokens (another 2,128,043 cached),
output 99,613. Not priced by the tool.

Result: 3 / 3 / 0 (blocking / should-fix / accepted risk). Of the findings of round 1 only 5 (colours) was not fixed; that is R2-4.

| Finding | Decision | Reasoning | Where |
|---|---|---|---|
| R2-1 A link to a place in the document, further on, gets the address of the licence | TAKEN | Only a link inside the credit line counts. Test with such a link and a normal one | `AddLink` |
| R2-2 Addresses of more than 200 characters are cut off | TAKEN | Only titles and names are shortened | `Openverse.Read` |
| R2-3 A site that sends headers and then nothing | TAKEN | 30 seconds between two pieces | `Openverse.Get` |
| R2-4 Colours are turned into those of the screen; grey JPEGs are saved again | TAKEN-DIFFERENTLY | No Windows Imaging Component: the pixels stay as they are and their own profile goes along, so nothing has to be converted. A CMYK or grey profile is left out, because the new picture is RGB; GDI+ converts CMYK in its own way. That is not tested | `Openverse.Prepare`, `Draw` |
| R2-5 Enter stops the search, closes the window, or searches again | TAKEN | The focus goes to the photos, where Enter inserts | `PhotoForm` |
| R2-6 A damaged compressed answer; a JPEG that is cut off without anyone noticing | TAKEN in part | The first is caught. The second needs a server that gives no length and stops halfway; looking for the end mark would refuse good photos that have something after it | `Openverse.Get` |

From its list of assumptions these got a test: all eight EXIF turns with a picture that differs in every corner, the size of the first link, and Reject on an empty heading and an
empty list item for a photo, a table and a chart. No reviewer has read the fixes of this round.
