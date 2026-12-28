using System.Data;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Woord.MailMerge;

/// <summary>What went wrong, in words for the user. Never with the password or the token.</summary>
public sealed class XafException(string message) : Exception(message);

/// <summary>
/// Reads records from the Web API of an XAF application: a login that gives a token, and then OData. The password and the token go to the address of the source and nowhere
/// else: no redirects, and of a link to the next page only the query counts.
/// </summary>
public sealed partial class XafApi(string address, string userName, string password) : IDisposable
{
    const int MaxMessage = 500, MaxLoginMessage = 200;

    readonly Uri root = Root(address);
    readonly HttpClient client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All }) { Timeout = Timeout.InfiniteTimeSpan };
    string? token;

    /// <summary>Between two pieces of an answer. An XAF application that nobody has used for a while takes long to start.</summary>
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(100);

    public void Dispose() => client.Dispose();

    /// <summary>Where the application is, from what the user typed or copied out of a browser. It ends with a slash: without it "hr" in https://server/hr would be left out.</summary>
    internal static Uri Root(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) throw new XafException("Fill in the address of the application.");
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var typed) || typed.Scheme != Uri.UriSchemeHttps && typed.Scheme != Uri.UriSchemeHttp || typed.Host.Length == 0)
            throw new XafException("The address has to start with https:// or http://, for example https://myserver/myapp");
        return new UriBuilder(typed.Scheme, typed.Host, typed.Port, OwnPages().Replace(typed.AbsolutePath, "").TrimEnd('/') + "/").Uri;
    }

    [GeneratedRegex(@"/(api/odata|api/Authentication|swagger)(/.*)?$", RegexOptions.IgnoreCase)] private static partial Regex OwnPages();

    /// <summary>The password would go over the network as it is.</summary>
    internal static bool IsOpen(string address) => Uri.TryCreate(address.Trim(), UriKind.Absolute, out var typed) && typed.Scheme == Uri.UriSchemeHttp && !typed.IsLoopback;

    // ---------------------------------------------------------------- asking

    /// <summary>Signs in as well, although the names are there for everyone: then the user knows that the login is right.</summary>
    public async Task<List<string>> EntitiesAsync(CancellationToken cancellation = default)
    {
        await LoginAsync(cancellation);
        var answer = await Send(new(HttpMethod.Get, new Uri(root, "api/odata")), cancellation);
        if (answer.Status != HttpStatusCode.OK) throw Refused(answer, "the list of entities");
        using var json = Parse(answer);
        return [.. Values(json).EnumerateArray().Where(e => Text(e, "kind") is "" or "EntitySet").Select(e => Text(e, "name")).Where(n => Name().IsMatch(n)).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The records that the user may see, at most <paramref name="limit"/>.</summary>
    /// <param name="filter">City eq 'Delft', or all the options: $filter=...&amp;$select=...</param>
    public async Task<DataTable> ReadAsync(string entity, string filter, int limit = int.MaxValue, CancellationToken cancellation = default)
    {
        if (entity.Length == 0) throw new XafException("Choose an entity.");
        if (!Name().IsMatch(entity)) throw new XafException($"{entity} is not the name of an entity.");
        var options = Options(filter);
        var top = limit < int.MaxValue && !options.Any(o => o.StartsWith("$top=", StringComparison.OrdinalIgnoreCase)) ? $"$top={limit}" : null;
        static string Query(IEnumerable<string> options) => string.Join("&", options) is { Length: > 0 } query ? "?" + query : "";

        await LoginAsync(cancellation);
        var records = new Records();
        var query = Query(top == null ? options : options.Append(top));
        for (var seen = new HashSet<string> { Uri.UnescapeDataString(query) }; ;) // the server can write a quote as it is, or as %27
        {
            var page = new Uri(root, $"api/odata/{entity}{query}");
            var answer = await Send(new(HttpMethod.Get, page), cancellation);
            if (answer.Status == HttpStatusCode.BadRequest && top != null && seen.Count == 1)
            {
                // The server may allow fewer. When the filter is wrong, this gives the same error again.
                (query, top) = (Query(options), null);
                seen.Add(Uri.UnescapeDataString(query));
                continue;
            }
            if (answer.Status != HttpStatusCode.OK) throw Refused(answer, entity);
            using var json = Parse(answer);
            foreach (var record in Values(json).EnumerateArray())
            {
                cancellation.ThrowIfCancellationRequested();
                if (records.Count >= limit) break;
                if (record.ValueKind != JsonValueKind.Object) throw Unreadable();
                try { records.Add(record); }
                catch (InvalidOperationException) { throw Unreadable(); } // a text with half an emoji in it
            }
            if (records.Count >= limit || Link(json.RootElement, "") is not { } link) return records.ToTable();
            // The server can call itself by another name than the user does, so of its link only the query counts. That is all there is to it when it is about the same entity.
            if (!Uri.TryCreate(page, link, out var next) || !Uri.UnescapeDataString(next.AbsolutePath).EndsWith("/api/odata/" + entity, StringComparison.OrdinalIgnoreCase) || next.Query.Length < 2 || !seen.Add(Uri.UnescapeDataString(next.Query)))
                throw new XafException($"The server gives {entity} in parts, in a way that Woord does not know.");
            query = next.Query;
        }
    }

    /// <summary>Once, and never again by itself: XAF locks an account after too many wrong passwords.</summary>
    async Task LoginAsync(CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(userName)) throw new XafException("Fill in the user name.");
        var body = JsonSerializer.Serialize(new { userName, password });
        var answer = await Send(new(HttpMethod.Post, new Uri(root, "api/Authentication/Authenticate")) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, cancellation);
        var text = Plain(answer);
        if (answer.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            // It can say that the account is locked. Not when it repeats what was sent.
            var reason = text is { Length: > 0 and <= MaxLoginMessage } && !HasSecret(text) ? OneLine(text) : "The user name or the password is not right.";
            throw new XafException($"{root.Host} does not accept this login. {reason}");
        }
        if ((int)answer.Status >= 500) throw Refused(answer, "the login");
        if (answer.Status != HttpStatusCode.OK || text == null || !Token().IsMatch(text))
            throw new XafException($"There is no Web API of an XAF application at {root}. Fill in the address of the application itself, without the name of a page.");
        token = text;
    }

    [GeneratedRegex(@"\A[\w.~+/=-]+\z", RegexOptions.ECMAScript)] private static partial Regex Token();
    [GeneratedRegex(@"\A\w+\z")] private static partial Regex Name();

    /// <summary>The options of OData, ready for an address. The user types them as they are, with spaces and accents.</summary>
    static List<string> Options(string filter)
    {
        filter = LineEnds().Replace(filter, " ").Trim().TrimStart('?', ' ');
        if (filter.Length == 0) return [];
        if (!Option().IsMatch(filter)) return ["$filter=" + Uri.EscapeDataString(filter)];
        return [.. Parts().Matches(filter).Select(m => m.Value.Trim().Split('=', 2, StringSplitOptions.TrimEntries)).Where(o => o[0].Length > 0)
            .Select(o => Uri.EscapeDataString(o[0]).Replace("%24", "$") + (o.Length > 1 ? "=" + Uri.EscapeDataString(o[1]) : ""))];
    }

    [GeneratedRegex(@"\A\$\w+\s*=")] private static partial Regex Option();
    /// <summary>Between the &amp; signs, but not those in quotes: Name eq 'R&amp;D'. A quote in a text is written twice, which also fits.</summary>
    [GeneratedRegex(@"(?:'[^']*(?:'|\z)|[^&'])+")] private static partial Regex Parts();
    [GeneratedRegex(@"[\r\n]+")] private static partial Regex LineEnds();

    // ---------------------------------------------------------------- the connection

    sealed record Answer(HttpStatusCode Status, string Type, byte[] Data);

    async Task<Answer> Send(HttpRequestMessage request, CancellationToken stop)
    {
        using var _ = request;
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var cancellation = patience.Token;
        patience.CancelAfter(Patience);
        request.Headers.Accept.Add(new("application/json"));
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var place = response.Headers.Location is { } location && Uri.TryCreate(request.RequestUri, location, out var there) && there.Scheme.StartsWith("http") && !HasSecret(Uri.UnescapeDataString(there.Host + there.AbsolutePath)) ? " to " + Shorten(there.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)) : " elsewhere";
                throw new XafException($"{root.Host} sends Woord{place}, and a password does not go along. If that is the right place, fill in that address.");
            }
            using var data = new MemoryStream();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
            var buffer = new byte[81920];
            for (int read; (read = await stream.ReadAsync(buffer, cancellation)) > 0;)
            {
                data.Write(buffer, 0, read);
                patience.CancelAfter(Patience);
            }
            return new(response.StatusCode, response.Content.Headers.ContentType?.MediaType ?? "", data.ToArray());
        }
        // The reason is inside: a certificate that Windows does not trust, or a server that only knows http.
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError) { throw new XafException($"There is no secure connection with {root.Host}. {Safe((e.InnerException ?? e).Message)}"); }
        catch (HttpRequestException e) { throw new XafException($"{root.Host} cannot be reached. {Safe(e.Message)}"); }
        catch (Exception e) when (e is IOException or InvalidDataException) { throw new XafException($"The connection with {root.Host} was lost."); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new XafException($"{root.Host} takes too long to answer."); }
    }

    XafException Refused(Answer answer, string what) => new(answer.Status switch
    {
        HttpStatusCode.Unauthorized => $"{root.Host} accepted the login, but not for {what}.",
        HttpStatusCode.Forbidden => $"{userName} may not read {what}.",
        HttpStatusCode.NotFound => $"{root.Host} does not have {what}.",
        _ when Reason(answer) is { } reason => $"{root.Host} does not give {what}. {reason}",
        _ => $"{root.Host} does not give {what} ({(int)answer.Status})."
    });

    /// <summary>What OData says about a wrong filter. What is wrong inside the server comes with it, and is not for the user.</summary>
    string? Reason(Answer answer)
    {
        try
        {
            using var json = JsonDocument.Parse(answer.Data);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && Text(error, "message") is { Length: > 0 } text && !HasSecret(text) ? Shorten(OneLine(text)) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>A server can repeat what it was sent, also as it was sent: in JSON.</summary>
    bool HasSecret(string text) => new[] { password, JsonSerializer.Serialize(password)[1..^1], token ?? "" }.Any(s => s.Length > 0 && text.Contains(s, StringComparison.OrdinalIgnoreCase)); // the name of a server is in small letters
    string Safe(string text) => HasSecret(text) ? "" : text;

    /// <summary>The token and the reason of a refusal come as text, or as a string of JSON. Null for anything else, such as a page.</summary>
    static string? Plain(Answer answer)
    {
        if (answer.Type == "text/plain") return Encoding.UTF8.GetString(answer.Data).Trim().Trim('"');
        if (answer.Type != "application/json") return null;
        try { return JsonSerializer.Deserialize<string>(answer.Data); }
        catch (JsonException) { return null; }
    }

    static string Shorten(string text) => text.Length > MaxMessage ? text[..MaxMessage] + "..." : text;
    static string OneLine(string text) => Blank().Replace(text, " ").Trim();
    [GeneratedRegex(@"[\s\p{C}]+")] private static partial Regex Blank();

    static XafException Unreadable() => new("The server gave an answer that Woord cannot read.");

    static JsonDocument Parse(Answer answer)
    {
        try { return JsonDocument.Parse(answer.Data); }
        catch (JsonException) { throw Unreadable(); }
    }

    static JsonElement Values(JsonDocument json) =>
        json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("value", out var values) && values.ValueKind == JsonValueKind.Array ? values : throw Unreadable();

    static string Text(JsonElement of, string name) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    /// <summary>To the next page of the records, or of a list inside a record. OData 4.01 may leave out "odata.".</summary>
    static string? Link(JsonElement of, string property) =>
        Text(of, property + "@odata.nextLink") is { Length: > 0 } link || (link = Text(of, property + "@nextLink")).Length > 0 ? link : null;

    // ---------------------------------------------------------------- the records

    /// <summary>
    /// Records as a table. They can differ in their fields: XAF leaves out what the user may not see. JSON does not tell a date from text, so that is decided for a whole column.
    /// </summary>
    sealed class Records
    {
        readonly DataTable table = new();
        readonly Dictionary<string, DataColumn> columns = []; // by path: a table does not tell Name from NAME
        readonly HashSet<string> objects = [];

        public int Count => table.Rows.Count;

        public void Add(JsonElement record)
        {
            var values = new List<(DataColumn Column, object Value)>();
            Collect(record, "", values);
            var row = table.NewRow();
            foreach (var (column, value) in values) row[column] = value;
            table.Rows.Add(row);
        }

        void Collect(JsonElement record, string path, List<(DataColumn, object)> values)
        {
            foreach (var property in record.EnumerateObject())
            {
                if (property.Name.Contains('@') || property.Name.StartsWith('#')) continue; // about a field, or an action
                var (name, value) = (path + property.Name, property.Value);
                if (value.ValueKind == JsonValueKind.Object)
                {
                    objects.Add(name);
                    Collect(value, name + " ", values);
                    continue;
                }
                if (!columns.TryGetValue(name, out var column))
                {
                    MergeSource.AddColumn(table, name, typeof(object));
                    columns.Add(name, column = table.Columns[^1]);
                }
                values.Add((column, value.ValueKind switch
                {
                    JsonValueKind.String => value.GetString()!,
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number => Number(value),
                    JsonValueKind.Array when Link(record, property.Name) != null => $"{value.GetArrayLength()}+",
                    JsonValueKind.Array => (long)value.GetArrayLength(),
                    _ => DBNull.Value
                }));
            }
        }

        static object Number(JsonElement value) =>
            value.TryGetInt64(out var whole) ? whole
            : value.TryGetDecimal(out var number) && (number != 0 || value.GetDouble() == 0) ? number // 1e-30 would become 0
            : value.GetDouble();

        public DataTable ToTable()
        {
            var rows = table.Rows.Cast<DataRow>().ToList();
            foreach (var (name, column) in columns)
            {
                // Of a record without a department, while others have one: those have a column for each of its fields.
                if (objects.Contains(name) && rows.All(r => r.IsNull(column))) table.Columns.Remove(column);
                else Settle(column, rows);
            }
            return table;
        }

        /// <summary>One kind of value for the whole column, or the grid cannot sort it. As text when there is no other way.</summary>
        static void Settle(DataColumn column, List<DataRow> rows)
        {
            var filled = rows.Where(r => !r.IsNull(column)).ToList();
            var kinds = filled.Select(r => r[column].GetType()).Distinct().ToList();
            if (kinds.Count > 1)
            {
                var numbers = kinds.All(k => k == typeof(long) || k == typeof(decimal) || k == typeof(double));
                foreach (var row in filled)
                    row[column] = !numbers ? Convert.ToString(row[column], CultureInfo.CurrentCulture) : kinds.Contains(typeof(double)) ? Convert.ToDouble(row[column]) : Convert.ToDecimal(row[column]);
            }
            if (kinds is not [var kind] || kind != typeof(string)) return;
            var dates = new List<DateTime>();
            foreach (var row in filled)
            {
                if (Date((string)row[column]) is not { } date) return;
                dates.Add(date);
            }
            foreach (var (row, date) in filled.Zip(dates)) row[column] = date == default ? DBNull.Value : date; // never filled in; with a time in it, it is a time
        }

        /// <summary>The date and time as they are written. The offset is that of the server, and there the application shows them so.</summary>
        static DateTime? Date(string text) =>
            text.Length is >= 10 and <= 35 && DateTime.TryParseExact(Offset().Replace(text, ""), ["yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    [GeneratedRegex(@"(?<=T.*)(Z|[+-]\d\d:\d\d)\z")] private static partial Regex Offset();
}
