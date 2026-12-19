using PyroNet;
using PyroNet.Filters;
using PyroNet.TL.Schema;
using PyroNetDocs;

PyroNetClient.EnableConsoleLogging(PyroNetLogLevel.Info);

var apiId = int.TryParse(Environment.GetEnvironmentVariable("TELEGRAM_API_ID"), out var id)
    ? id
    : throw new InvalidOperationException("Set TELEGRAM_API_ID.");
var apiHash = Environment.GetEnvironmentVariable("TELEGRAM_API_HASH")
    ?? throw new InvalidOperationException("Set TELEGRAM_API_HASH.");
var botToken = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN")
    ?? throw new InvalidOperationException("Set TELEGRAM_BOT_TOKEN.");
var schemaUrl = Environment.GetEnvironmentVariable("PYRONET_SCHEMA_URL");

var sync = new SchemaSyncService(schemaUrl);
await sync.SyncAsync();
Console.WriteLine($"[DocsSync] Loaded Layer {sync.Current?.Layer} ({sync.Current?.TypeCount} types, {sync.Current?.FunctionCount} methods)");

if (args.Contains("--check"))
{
    Console.WriteLine($"[Check] SearchTypes('Message'): {sync.SearchTypes("Message", 3).Count}");
    Console.WriteLine($"[Check] SearchMethods('SendMessage'): {sync.SearchMethods("SendMessage", 3).Count}");
    return;
}

using var cts = new CancellationTokenSource();

// Auto-sync docs schema every 15 minutes when WorldOfPyroNet/PyroNet updates
_ = Task.Run(async () =>
{
    using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
    while (await timer.WaitForNextTickAsync(cts.Token))
    {
        try
        {
            if (await sync.SyncAsync(cts.Token))
                Console.WriteLine($"[DocsSync] Updated to Layer {sync.Current?.Layer}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DocsSync] Auto-sync failed: {ex.Message}");
        }
    }
}, cts.Token);

await using var client = new PyroNetClient(new PyroNetOptions(
    SessionName: "pyronet_docs_bot",
    ApiId: apiId,
    ApiHash: apiHash,
    BotToken: botToken));

const string DocsUrl = "https://worldofpyronet.github.io/PyroNet/";
const string NuGetUrl = "https://www.nuget.org/packages/PyroNet";
const string RepoUrl = "https://github.com/WorldOfPyroNet/PyroNet";
const string UpdatesUrl = "https://t.me/PyroNetUpdates";
const string ChatUrl = "https://t.me/PyroNetChat";

static ReplyInlineMarkup DocsButtons() => new()
{
    Rows =
    [
        new KeyboardInlineButtonRow
        {
            Buttons =
            [
                new KeyboardInlineButton { Text = "Docs", Type = new InlineButtonTypeUrl { Url = DocsUrl } },
                new KeyboardInlineButton { Text = "NuGet", Type = new InlineButtonTypeUrl { Url = NuGetUrl } },
                new KeyboardInlineButton { Text = "GitHub", Type = new InlineButtonTypeUrl { Url = RepoUrl } },
            ]
        },
        new KeyboardInlineButtonRow
        {
            Buttons =
            [
                new KeyboardInlineButton { Text = "Updates", Type = new InlineButtonTypeUrl { Url = UpdatesUrl } },
                new KeyboardInlineButton { Text = "Support Chat", Type = new InlineButtonTypeUrl { Url = ChatUrl } },
            ]
        }
    ]
};

static Task ReplyRichAsync(PyroNetClient c, PyroNet.TL.Message msg, (string Message, List<IMessageEntity> Entities) rich, bool includeButtons = true)
    => c.Api.Messages.SendMessageAsync(
        peer: c.ResolvePeer(msg.Chat.Id),
        message: rich.Message,
        randomId: Random.Shared.NextInt64(),
        noWebpage: true,
        replyTo: new InputReplyToMessage { ReplyToMsgId = msg.Id },
        replyMarkup: includeButtons ? DocsButtons() : null,
        entities: rich.Entities);

static (string Message, List<IMessageEntity> Entities) BuildTypeRich(SchemaTypeDoc t)
{
    var props = t.Fields.Count == 0
        ? "/* no fields */"
        : string.Join(",\n    ", t.Fields.Take(6).Select(f => $"{f.Name} = /* {f.Type} */ default!"));
    var code = t.Fields.Count == 0
        ? $"var obj = new {t.Name}();"
        : $"var obj = new {t.Name}\n{{\n    {props}\n}};";

    return new RichTextBuilder()
        .Bold("Type: ").Code(t.Name).Text($" ({t.Ctor})\n")
        .Bold("Interface: ").Code(t.Iface).Text("\n")
        .Bold("Raw TL: ").Code(t.RawName).Text("\n\n")
        .Pre(code, "csharp")
        .Build();
}

static (string Message, List<IMessageEntity> Entities) BuildMethodRich(SchemaMethodDoc m)
{
    var args = m.Params.Count == 0
        ? string.Empty
        : "\n    " + string.Join(",\n    ", m.Params.Take(6).Select(p => $"{p.Name}: /* {p.Type} */ default!"));
    var code = args.Length == 0
        ? $"var res = await client.Api.{m.Ns}.{m.Method}();"
        : $"var res = await client.Api.{m.Ns}.{m.Method}({args});";

    return new RichTextBuilder()
        .Bold("Method: ").Code($"client.Api.{m.Ns}.{m.Method}").Text($" ({m.Ctor})\n")
        .Bold("Returns: ").Code(m.Ret).Text("\n")
        .Bold("Raw TL: ").Code(m.RawName).Text("\n\n")
        .Pre(code, "csharp")
        .Build();
}

static InputBotInlineMessageText ToInlineText((string Message, List<IMessageEntity> Entities) rich) => new()
{
    NoWebpage = true,
    Message = rich.Message,
    Entities = rich.Entities,
    ReplyMarkup = DocsButtons(),
};

// Inline mode handler (@PyroNetBotDocsBot <query>)
client.OnRawUpdate += async update =>
{
    IEnumerable<IUpdate> items = update switch
    {
        UpdateBotInlineQuery single => [single],
        UpdateShort us => [us.Update],
        Updates u => u.UpdatesValue,
        UpdatesCombined uc => uc.Updates,
        _ => [],
    };

    foreach (var item in items)
    {
        if (item is not UpdateBotInlineQuery iq) continue;

        try
        {
            var q = iq.Query.Trim();
            var results = new List<IInputBotInlineResult>();

            if (string.IsNullOrEmpty(q) || "install".Contains(q, StringComparison.OrdinalIgnoreCase) || "nuget".Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                var rich = new RichTextBuilder()
                    .Bold("Install PyroNet from NuGet\n\n")
                    .Pre("dotnet add package PyroNet", "bash")
                    .Text("\n\nDocs: ").Text(DocsUrl)
                    .Build();

                results.Add(new InputBotInlineResult
                {
                    Id = "guide_install",
                    Type = "article",
                    Title = "Install PyroNet (NuGet)",
                    Description = "dotnet add package PyroNet",
                    Url = NuGetUrl,
                    SendMessage = ToInlineText(rich),
                });
            }

            if (string.IsNullOrEmpty(q) || "quickstart".Contains(q, StringComparison.OrdinalIgnoreCase) || "bot".Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                var rich = new RichTextBuilder()
                    .Bold("PyroNet Bot Quick Start\n\n")
                    .Pre(
                        "await using var client = new PyroNetClient(new PyroNetOptions(\"bot\", apiId, apiHash, BotToken: token));\n" +
                        "client.AddMessageHandler(Filter.Command(\"start\"), (c, m) => m.ReplyAsync(c, \"Hello!\"));\n" +
                        "await client.StartAsync();",
                        "csharp")
                    .Build();

                results.Add(new InputBotInlineResult
                {
                    Id = "guide_quickstart",
                    Type = "article",
                    Title = "PyroNet Bot Quick Start",
                    Description = "Minimal bot with Filter.Command",
                    Url = DocsUrl,
                    SendMessage = ToInlineText(rich),
                });
            }

            if (string.IsNullOrEmpty(q) || "filters".Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                var rich = new RichTextBuilder()
                    .Bold("Filters & Handlers\n\n")
                    .Pre(
                        "client.AddMessageHandler(\n" +
                        "    Filter.Command(\"ping\") & (Filter.Private | Filter.Group) & !Filter.Outgoing,\n" +
                        "    async (c, msg) => await msg.ReplyAsync(c, \"Pong!\"));",
                        "csharp")
                    .Build();

                results.Add(new InputBotInlineResult
                {
                    Id = "guide_filters",
                    Type = "article",
                    Title = "Filters & Handlers",
                    Description = "Filter.Command, Private, Group, Text, &, |, !",
                    Url = $"{DocsUrl}#filters",
                    SendMessage = ToInlineText(rich),
                });
            }

            if (string.IsNullOrEmpty(q) || "logging".Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                var rich = new RichTextBuilder()
                    .Bold("Opt-in Logging\n\n")
                    .Pre("PyroNetClient.EnableConsoleLogging(PyroNetLogLevel.Debug);", "csharp")
                    .Build();

                results.Add(new InputBotInlineResult
                {
                    Id = "guide_logging",
                    Type = "article",
                    Title = "Opt-in Logging",
                    Description = "PyroNetClient.EnableConsoleLogging / SetLogCallback",
                    Url = $"{DocsUrl}#logging",
                    SendMessage = ToInlineText(rich),
                });
            }

            foreach (var m in sync.SearchMethods(q, 6))
            {
                results.Add(new InputBotInlineResult
                {
                    Id = $"m_{m.RawName}",
                    Type = "article",
                    Title = $"{m.Ns}.{m.Method}",
                    Description = $"{m.RawName} -> {m.Ret}",
                    Url = $"{DocsUrl}#available-methods",
                    SendMessage = ToInlineText(BuildMethodRich(m)),
                });
            }

            foreach (var t in sync.SearchTypes(q, 5))
            {
                results.Add(new InputBotInlineResult
                {
                    Id = $"t_{t.RawName}",
                    Type = "article",
                    Title = t.Name,
                    Description = $"{t.Iface} ({t.Ctor})",
                    Url = $"{DocsUrl}#available-types",
                    SendMessage = ToInlineText(BuildTypeRich(t)),
                });
            }

            await client.InvokeAsync(new MessagesSetInlineBotResultsFunc
            {
                QueryId = iq.QueryId,
                Results = results.Take(15).ToList(),
                CacheTime = 60,
            });
            Console.WriteLine($"[Inline] query=\"{q}\" -> {Math.Min(results.Count, 15)} results");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Inline] Error: {ex.Message}");
        }
    }
};

client.AddMessageHandler(Filter.Command(["start", "help"]), async (c, msg) =>
{
    var snap = sync.Current;
    var rich = new RichTextBuilder()
        .Bold($"PyroNet Documentation Bot (Layer {snap?.Layer})\n\n")
        .Bold("Commands:\n")
        .Code("/install").Text(" - NuGet install & quick start\n")
        .Code("/layer").Text(" - Live schema stats & sync time\n")
        .Code("/types <query>").Text(" - Search TL types\n")
        .Code("/methods <query>").Text(" - Search RPC methods\n")
        .Code("/type <name>").Text(" - Inspect a TL type\n")
        .Code("/method <name>").Text(" - Inspect an RPC method\n")
        .Code("/examples").Text(" - Bot & NTgCalls snippets\n")
        .Code("/refresh").Text(" - Sync latest schema from GitHub\n\n")
        .Bold("Inline mode: ").Code("@PyroNetBotDocsBot <query>")
        .Build();

    await ReplyRichAsync(c, msg, rich);
});

client.AddMessageHandler(Filter.Command("install"), async (c, msg) =>
{
    var rich = new RichTextBuilder()
        .Bold("Install PyroNet from NuGet\n\n")
        .Pre("dotnet add package PyroNet", "bash")
        .Text("\n\n")
        .Bold("Quick Start\n")
        .Pre(
            "await using var client = new PyroNetClient(new PyroNetOptions(\"bot\", apiId, apiHash, BotToken: token));\n" +
            "await client.StartAsync();",
            "csharp")
        .Build();

    await ReplyRichAsync(c, msg, rich);
});

client.AddMessageHandler(Filter.Command("layer"), async (c, msg) =>
{
    var snap = sync.Current;
    if (snap is null)
    {
        await msg.ReplyAsync(c, "Schema not loaded yet.");
        return;
    }

    var rich = new RichTextBuilder()
        .Bold($"PyroNet Schema Layer {snap.Layer}\n\n")
        .Bold("Types: ").Code(snap.TypeCount.ToString()).Text("\n")
        .Bold("Methods: ").Code(snap.FunctionCount.ToString()).Text("\n")
        .Bold("Synced: ").Code($"{snap.SyncedAt:u}")
        .Build();

    await ReplyRichAsync(c, msg, rich);
});

client.AddMessageHandler(Filter.Command("refresh"), async (c, msg) =>
{
    var updated = await sync.SyncAsync();
    var snap = sync.Current;
    var rich = new RichTextBuilder()
        .Bold(updated ? $"Updated to Layer {snap?.Layer}\n" : $"Already up to date (Layer {snap?.Layer})\n")
        .Text($"Types: {snap?.TypeCount}, Methods: {snap?.FunctionCount}")
        .Build();

    await ReplyRichAsync(c, msg, rich, includeButtons: false);
});

client.AddMessageHandler(Filter.Command("types"), async (c, msg) =>
{
    var q = (msg.Text ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? string.Empty;
    var items = sync.SearchTypes(q, 10);
    if (items.Count == 0)
    {
        await msg.ReplyAsync(c, "No matching types found.");
        return;
    }

    var rb = new RichTextBuilder().Bold("Matching TL Types:\n\n");
    foreach (var t in items)
        rb.Text("- ").Code(t.Name).Text($" : {t.Iface} ({t.Ctor})\n");

    await ReplyRichAsync(c, msg, rb.Build(), includeButtons: false);
});

client.AddMessageHandler(Filter.Command("methods"), async (c, msg) =>
{
    var q = (msg.Text ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? string.Empty;
    var items = sync.SearchMethods(q, 10);
    if (items.Count == 0)
    {
        await msg.ReplyAsync(c, "No matching methods found.");
        return;
    }

    var rb = new RichTextBuilder().Bold("Matching RPC Methods:\n\n");
    foreach (var m in items)
        rb.Text("- ").Code($"{m.Ns}.{m.Method}").Text($" -> {m.Ret}\n");

    await ReplyRichAsync(c, msg, rb.Build(), includeButtons: false);
});

client.AddMessageHandler(Filter.Command("type"), async (c, msg) =>
{
    var q = (msg.Text ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? string.Empty;
    var item = sync.SearchTypes(q, 1).FirstOrDefault();
    if (item is null)
    {
        await msg.ReplyAsync(c, "Type not found.");
        return;
    }
    await ReplyRichAsync(c, msg, BuildTypeRich(item));
});

client.AddMessageHandler(Filter.Command("method"), async (c, msg) =>
{
    var q = (msg.Text ?? string.Empty).Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).Skip(1).FirstOrDefault() ?? string.Empty;
    var item = sync.SearchMethods(q, 1).FirstOrDefault();
    if (item is null)
    {
        await msg.ReplyAsync(c, "Method not found.");
        return;
    }
    await ReplyRichAsync(c, msg, BuildMethodRich(item));
});

client.AddMessageHandler(Filter.Command("examples"), async (c, msg) =>
{
    var rich = new RichTextBuilder()
        .Bold("PyroNet Examples\n\n")
        .Pre(
            "// Message handler with composable filters\n" +
            "client.AddMessageHandler(\n" +
            "    Filter.Command(\"ping\") & (Filter.Private | Filter.Group),\n" +
            "    async (c, m) => await m.ReplyAsync(c, \"Pong!\"));",
            "csharp")
        .Text("\n\n")
        .Code("BasicBot").Text(", ").Code("EchoBot").Text(", ").Code("CommandBot").Text(", ")
        .Code("FiltersBot").Text(", ").Code("CallbackQueryBot").Text(", ").Code("ConversationBot").Text(", ")
        .Code("RichMediaBot").Text(", ").Code("StringSessionGenerator").Text(", ").Code("UserbotCalls")
        .Build();

    await ReplyRichAsync(c, msg, rich);
});

await client.StartAsync();
Console.WriteLine("PyroNetDocs bot is running.");
await Task.Delay(Timeout.Infinite, cts.Token);
