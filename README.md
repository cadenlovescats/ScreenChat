# ScreenChat

Press **Ctrl+Shift+Space** anywhere on Windows: ScreenChat takes a screenshot of the screen under your mouse, opens a small chat box in the corner, and Claude tells you what it sees. Then ask it anything about what's on your screen.

## Download

Get `ScreenChat.zip` from the [Releases](../../releases) page, unzip it, and run `ScreenChat.exe`.
Windows may say "Windows protected your PC" because the app isn't signed: click **More info > Run anyway**.

## Setup

You need your own Anthropic API key with some credit:

1. Sign in at [platform.claude.com](https://platform.claude.com), add credit under Billing, and create a key under API keys.
2. Run ScreenChat. It asks for the key the first time and remembers it.

To change the key later, right-click the tray icon > **Change API key…**

## Using it

- **Ctrl+Shift+Space**: screenshot + new chat
- **Enter**: send a question
- **Esc**: hide the chat box
- The bottom line shows the estimated cost of this chat and of all chats so far.
- To quit, right-click the tray icon > **Exit**. To start it with Windows, put a shortcut to the exe in `shell:startup`.

It uses Claude Haiku 5.5, which is cheap (well under a cent per question), and lets it ask Claude Opus for help on hard questions.

## Privacy

Each time you press the hotkey, a screenshot of your screen is sent to Anthropic's API. Don't press it while something private is on screen. Your API key is saved only on your own PC (as the `ANTHROPIC_API_KEY` user environment variable) and is only ever sent to Anthropic.

## Build from source

Open `ScreenChat.csproj` in Visual Studio 2022 or later (with the .NET desktop development workload) and press F5.
