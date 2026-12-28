# IMG-002: a photo from the web, with its credit line

Approved by Martin on 2026-12-27: a search window with thumbnails, source Openverse. The user picks; Woord embeds the photo and adds the credit line. Not
chosen: pasting a web address. The chat never loads a picture from the web by itself (D3); it may suggest a search term.

## Checked (official pages and three requests, 2026-12-28)

- The terms of Openverse (5 May 2022) allow use by an app. It has to say prominently that it was made using Openverse but is not endorsed or certified by it, and
  give the proper credit. No scraping, no way around the limits. Openverse does not check the licences: the user has to.
- Without a key: 100 requests a minute, 1,000 a day, and only **10 searches a day**. 20,000 thumbnails a day. Every answer says in its headers how many are
  left (`x-ratelimit-available-anon_search`). A free key raises the limits a little; it needs a name and an e-mail address.
- `GET /v1/images/?q=&page=&page_size=20&license_type=commercial,modification` gives 20 results of at most 240: title, creator, licence with version and address,
  the page of the photo, the address of the picture itself, a thumbnail at api.openverse.org (JPEG, 600 pixels wide), width and height. File type and size are
  often empty. Photos marked as mature are left out unless asked for.
- The picture itself is on the site it comes from, mostly Flickr (1024 pixels) and Wikimedia (up to tens of megabytes).
- A request that says it is a browser gets a page of Cloudflare instead of an answer.

## Change

**The window** (`PhotoForm`), opened with *Web Photo* on the Insert page: a box for the search and *Search*; the thumbnails with their titles; below them who made
the chosen photo and its licence, with a link to its page; *More* for the next 20; *Insert*. At the bottom: *Made using Openverse, which does not endorse or
certify Woord. Look at the page of the photo to check its licence.* And how many searches are left today. Nothing is sent before Search.

**`Openverse`**: the search, the thumbnails and the photo itself, without a window, so that it can be tested against a server of its own.

- Only photos that may be used commercially and changed. Woord makes them smaller, and a letter for work is commercial.
- The photo itself: only over https, also after a redirect; at most 40 MB; only when it is a JPEG or PNG by its first bytes. Wider or higher than 2,400
  pixels: made smaller, and saved as a JPEG, or the document becomes tens of megabytes.
- Requests name the program (`Woord`) and nothing else. No cookies.

**In the document**: a paragraph of its own after that of the cursor, as wide as the text and at most half a page high, as pictures of the chat. Under it the
credit line: *"Title" by Creator, CC BY-SA 2.0*, with links to the page of the photo and to the licence, small and in the style of the text. All of it is one step
in Undo. The title is also the description for screen readers. With *Track Edits* on this is not tracked: the user does it, not the chat.

**The chat** gets one sentence in its instructions: for a photo from the web, tell the user about *Web Photo* on the Insert page and suggest a search term.

## Choices of Claude

- Works without a key, with 10 searches a day. Looking at 20 photos costs one, *More* another one.
- No tool for the chat: a suggestion in its answer is enough.
- Always a credit line, also when the licence does not ask for one (CC0).

## Tests

- `Openverse` against a local server: the request that goes out; reading the answer, with empty fields; the limit reached (429); a page instead of an answer; no
  results; a picture that is too large, no picture, on http, redirected to http; made smaller; upside down by its EXIF.
- The credit line: title with quotes or line ends, no creator, CC0; the links; Undo; a header, a protected document, a list, a table cell.
- The window: nothing sent before Search; a second search while the first runs; the thumbnails of an old search; closing while it loads.
- By hand: the window in two skins with real photos, one search.
