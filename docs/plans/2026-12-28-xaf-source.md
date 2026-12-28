# DATA-003: an XAF application as data source

Asked by Martin: a source "XAF / OData" on the Data page: an address, a login, an entity with a filter. The records go to the mail merge, charts and tables as
those of any source. Decided by Martin: the password is plain text in `settings.json`, as connection strings are; only XAF with its JWT login; the filter is typed
as OData.

## Measured

Against the MainDemo of DevExpress 26.2.3 (EF Core, a copy with a database in memory), on 127.0.0.1:

- POST `api/Authentication/Authenticate` with `userName` and `password` gives the token as `text/plain`, or as a JSON string in quotes when JSON is asked for. A wrong password: 401 with
  a text. An address that has no such page: 405 with nothing in it.
- GET `api/odata` gives the names of the entities (`kind` = `EntitySet`), also without a token.
- GET `api/odata/Employee` gives all records at once; no pages. `$top=101` is refused (400): the template of XAF calls `EnableQueryFeatures(100)`.
- A wrong filter: 400 with `error.message` in words that a user can follow, and a stack trace in `innererror`. An unknown entity: 404. A wrong token: 401.
- Rights: records that the user may not see are not in the answer. Fields that the user may not see are not in the record at all, so records can differ in their fields.
- Dates are text with the offset of the server (`2026-12-31T00:00:00+01:00`), so the time as written is the one the XAF application shows. A date that was never filled in is
  `0001-01-01T00:00:00Z`. Decimals are numbers (`112.00`), an enum is the name of its value.
- References (Department) are not in the answer without `$expand`; with it they are an object in the record, and a collection is an array of objects.
- With `odata.metadata=full` every value has its type, but the answer is 3 to 10 times as large.

## Change

**`MergeSource`** gets `SourceKind.Xaf` ("XAF application") and the fields `Address`, `UserName`, `Password`, `Entity` and `Filter`. `IsDatabase` is new, and the chat uses that instead of
`!IsFile`: it writes SQL. A source without a name is called after its entity. `LoadAsync` goes to a new class `XafApi`.

**`XafApi`** (`Woord/MailMerge/XafApi.cs`), one `HttpClient` for each reading:

- *Address.* Only `http://` or `https://`. What a browser shows also works: `/api/odata...`, `/swagger...`, a query and a user name in the address are taken off. A path stays (an
  application under `/hr`), and always ends with a slash, or the login would go to the root of the server.
- *Login* at every reading; the token is kept nowhere, so it cannot have expired. Never a second try by itself: XAF locks an account after too many. A token has to look like one, or the
  address is no XAF Web API.
- *No redirects*: a password or token would go to another place. The message says where the server points to. No cookies. A certificate that Windows does not trust is refused, and the message says so.
- *Records*: `api/odata/<Entity>` with the options. `@odata.nextLink` (also `@nextLink`, OData 4.01) is followed, but only its query: the address stays that of the source, so the token never goes to
  another server, and it works behind a proxy that does not pass on its own name. A link to something else than this entity, without a query, or the same one twice is an error.
- *A preview* asks for `$top`, unless the filter has one. When the server answers that with 400, once more without it, with the same token.
- *Filter*: `City eq 'Delft'`. Text that starts with an option (`$filter=...&$select=Name&$expand=Department`) is taken as all the options. The values are encoded; the user types them as they are.
- *Columns* in the order in which they appear, also those that only later records have; empty where a record has none. An object gives columns with its name in front (`Department Title`); the column
  `Department` itself, from a record without a department, goes. A collection gives the number of its items, or `50+` when the server gives only the first 50. Names with `@` or `#` are not fields.
- *Values*: numbers as `long`, `decimal` or `double`, one kind for the whole column, or else text; true and false. A column of which every filled value is a date in the notation of OData becomes
  `DateTime`, with the time as written, not turned into that of this computer. Midnight on the first day of the year 1 is empty. Everything else is text.
- *Waiting*: 100 seconds without anything coming in, because an XAF application can take long to start. Cancel works at every moment.
- *Errors*, in words: wrong name or password (with the text of the server), no XAF Web API at this address, no such entity, no right to it, the `error.message` of a 400 (at most 500 characters, never
  `innererror`), a server error, not reachable, certificate, too slow. Never the password or the token.

**The window (`DataSourceForm`)** gets a third panel: Address, User name, Password (as dots), Entity (a list), Filter. Opening the list signs in and reads the names, as the list of sheets does. Choosing an entity
shows the preview. The fields are kept only for a source of this kind, so that no password stays behind. Another address, name or password empties the list, not the choice. *Add* takes the address and login along, as it does with a connection.

**Texts**: README, `docs/design.md` (D20), the hint of *Sources*, the message about more than 63 columns.

## Choices of Claude

- The time as written by the server, because that is what the XAF application itself shows.
- `http://` is allowed, for a server in the office or on this computer. The password then goes over the network as it is. The window says so when the address is not of this computer.
- No list of fields to choose from; `$select` in the filter does that.
- The chat gets no part in this source.

## Not tried

- XPO instead of EF Core, and a real XAF Web API that divides its answer into pages.

## Not in it

- Services without login or with another one; writing; actions; the captions of XAF for fields and enums.
- An older Woord that reads the settings does not know the kind `Xaf`, calls the settings damaged and keeps a copy; the same as with Excel (XLS-003).

## Tests

- A small server in the test with the answers measured above: login, both forms of the token, wrong password (one try), redirect (nothing goes there), next link with another host, the same link twice, `$top`
  refused, filter and options encoded, errors, HTML instead of JSON, Cancel, a server that is silent.
- Columns and values: records with other fields, a null reference first, collections, dates, the year 1, text that looks like a date in one record only, large numbers.
- The window: switching between sources changes nothing; the list; Add; the note about `http`.
- The chat does not see the source as a database.
- By hand: the MainDemo with the users Sam and John, and screenshots in two skins.
