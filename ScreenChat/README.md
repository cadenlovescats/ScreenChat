# ScreenChat

Press **Ctrl+Shift+Space** anywhere on Windows: ScreenChat takes a screenshot of the screen under your mouse, opens a small chat box in the corner, and Claude tells you what it sees. Then ask it anything about what's on your screen.

## Download

Get `ScreenChat.zip` from the [Releases](../../releases) page, unzip it, and run `ScreenChat.exe`.
Windows may say "Windows protected your PC" because the app isn't signed: click **More info > Run anyway**.

## Setup

You need your own Anthropic API key with some credit:

1. Sign in at [platform.claude.com](https://platform.claude.com), add credit under Billing, and create a key under API keys.
2. Run ScreenChat. It asks for the key the first time and remembers it.

To change the key or the hotkey later, right-click the tray icon > **Settings…**

## Using it

- **Ctrl+Shift+Space**: screenshot + new chat
- **Enter**: send a question
- **Esc**: hide the chat box
- The bottom line shows the estimated cost of this chat and of all chats so far.
- To quit, right-click the tray icon > **Exit**. To start it with Windows, turn that on in Settings.

## Picking a model

Click the model name at the top of the window. Haiku 5.5 is the default and the cheapest (well under a cent per question), and it can ask Claude Opus for help on hard questions. Sonnet 5.6, Opus 5.6 and Fable 5.2 are smarter and cost 20, 40 and 80 times more per token. Hover over the name to see the price.

## Screen control

Click the arrow button next to the text box to let Claude use your mouse and keyboard in that chat, then tell it what to do. It is off by default and turns off again with every new chat.

- It works on all of your screens. Claude looks at one at a time and switches when it needs to.
- **Your hotkey stops it** at any time. A blue bar at the top of the screen shows while Claude is working.
- It pauses by itself after 30 steps, so it can't run up a big bill.
- Claude is told to ask before it buys, sends, deletes or installs anything, and never to type passwords. That is an instruction, not a lock. It can make mistakes, and text on a web page can try to trick it, so watch it work and don't use it with banking or other sensitive apps open.
- It can't click in apps that run as administrator.

## Privacy

Each time you press the hotkey, a screenshot of your screen is sent to Anthropic's API. Screen control sends more screenshots while it works. Don't use either while something private is on screen. Your API key is saved only on your own PC (as the `ANTHROPIC_API_KEY` user environment variable) and is only ever sent to Anthropic.

## Build from source

Open `ScreenChat.csproj` in Visual Studio 2022 or later (with the .NET desktop development workload) and press F5.
