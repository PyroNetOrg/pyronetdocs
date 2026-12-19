# PyroNetDocs

Telegram Documentation & Inline Search Bot (**[@PyroNetBotDocsBot](https://t.me/PyroNetBotDocsBot)**) built with [PyroNet](https://www.nuget.org/packages/PyroNet).

## Features

- Uses `PyroNet` NuGet package (`1.0.2`)
- Auto-syncs live TL schema (`types`, `methods`, `layer`) every 15 minutes from `WorldOfPyroNet/PyroNet`
- Supports inline mode (`@PyroNetBotDocsBot <query>`) with C# snippets and doc links
- Commands: `/start`, `/help`, `/install`, `/layer`, `/types`, `/methods`, `/type`, `/method`, `/examples`, `/refresh`

## Community

- **Docs Bot:** [@PyroNetBotDocsBot](https://t.me/PyroNetBotDocsBot)
- **Updates:** https://t.me/PyroNetUpdates
- **Support Chat:** https://t.me/PyroNetChat

## Run Locally

```bash
export TELEGRAM_API_ID=123456
export TELEGRAM_API_HASH=your_api_hash
export TELEGRAM_BOT_TOKEN=your_bot_token
dotnet run -c Release
```
