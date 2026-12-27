# AI images through the chat (IMG-001): design

Approved by Martin on 2026-12-27. Points marked (Claude) were filled in by Claude and are open for a veto.

## Goal

The user asks the chat for a picture, reads and corrects the description, has it made, and puts it in the document.

```
+- Make an image ---------------------------------+
|        [ the picture, or "Making..." ]          |
| Description: [ A calm harbour at dawn, ...    ] |
| Shape: [ Landscape v ]                          |
| Goes to gemini-nano-banana-2.1 (Google)         |
|              [Insert]  [Make / Again]  [Cancel] |
+-------------------------------------------------+
```

## Decided by Martin

- A tool of the chat, with a window in which the user picks Insert, Again or Cancel. No ribbon button with its own prompt box.
- **Nothing goes to the image provider before the user has read the description and pressed Make.** The chat writes the description, so
  text of the document can be in it.
- Again makes a new picture from the description, which can be edited first. It does not retouch the picture that is there.
- Insert puts the picture in the document, no wider than the text; one Undo removes it. Cancel tells the chat to stop trying.
- The document is blocked while the window is open.
- A separate image model with its own key. Martin gets a Google key; OpenAI and xAI are built in too.

## Filled in (Claude)

- The image model has its own button on the AI page, Image Model, so it never shows in the list of chat models. The key of a chat model of
  the same provider is filled in to begin with.
- The description becomes the alternative text of the picture.
- No higher than half the text on a page, or a portrait would take a whole page. The user can drag it larger.
- What cannot be seen in the description (invisible characters, a lot of white space) is made visible or taken out, as for MCP tools.
- Errors of the image provider show in the window. The chat model only hears that the user closed it.
- Woord takes only picture data. An answer with a web address is refused, not downloaded (D3).
- OpenAI is asked for JPEG, because PNG makes a document several MB larger.

## Approaches considered

| Way | Trade-off | Outcome |
|---|---|---|
| A tool that calls a separate image model through LLMTornado | One more key to fill in; works next to every chat model | Chosen |
| The chat model draws the picture itself | Not possible with Claude | Dropped |
| An MCP server that makes images | Nothing to build, but no preview and no place in the document | Dropped |

## Not in this card

Retouching a picture, a picture as example, more than one picture at a time, making a picture without the chat, models of an own server.
