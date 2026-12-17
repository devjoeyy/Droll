# Droll

An agentic coding app that runs on your own hardware.

- **Droll.Server** hosts language models from Hugging Face with llama.cpp and serves them over HTTPS. Everything is set up in its terminal UI.
- **Droll.Client** is the coding agent that connects to it. It reads and changes your project and runs commands, and asks first.
- **Lantern.Tui** is the terminal UI library both are made with.

## Start the server

Needs Windows or Linux and the .NET 10 SDK, or no SDK at all with [one file for Windows](#install-on-windows) or [Linux](#one-file-for-linux). A GPU with a Vulkan driver (NVIDIA, AMD or Intel) is used when there is one.

```
dotnet run --project Droll.Server -c Release
```

1. Press `3`, pick a model with Enter, then pick a file with Enter. The usual choice is already selected, and *Runs on* tells whether it fits your GPU.
2. Press `2` and then `T` to try it. *Context* is how many tokens a conversation can have. It starts out automatic: as much as the model supports and fits into the GPU memory next to it without slowing it down, between 16K and 128K tokens. A larger number works too, for example when a long memory matters more than speed. Every model has a limit that it was made for, see *Longest context*. *GPU 16/48 layers, 32 split GPU+CPU* means that a mixture of experts model is too large for the GPU: 16 layers are completely on it, and the CPU runs the experts of the other 32.
3. Press `5` and set up GitHub sign in, see below.
4. To connect from other computers, change *Reachable from* on the same page. The address to type there is on the *Home* page: press `I`, or click *show IP*.

`--headless` starts the server without the terminal UI, with the same settings.

Settings, the certificate, sessions and logs are in `%LOCALAPPDATA%\Droll`, on Linux in `~/.local/share/Droll`, or in the folder that `DROLL_DATA` names. `settings.json` contains the GitHub client secret, so do not share it.

### Install on Windows

This builds the server and the client as one file each, which contain everything they need, and copies them to `C:\Program Files\Droll`. Windows asks for permission to write there. Close both programs first, also to update them.

```
powershell -ExecutionPolicy Bypass -File install-windows.ps1
```

`-InstallFolder` chooses another folder, and `-SkipBuild` installs what is already in `publish/windows`. With the folder in the `PATH`, `droll` and `Droll.Server` start from everywhere.

### One file for Linux

This makes `publish/linux/Droll.Server`, on Windows too. It is the only file to copy, and contains .NET and llama.cpp. The client works the same way, see [Start the client](#start-the-client).

```
dotnet publish Droll.Server -p:PublishProfile=Linux
```

On the Linux computer (x64), here with Arch:

```
sudo pacman -S --needed icu vulkan-icd-loader
install -Dm755 Droll.Server ~/.local/bin/droll-server
~/.local/bin/droll-server
```

The GPU also needs its own Vulkan driver: `nvidia-utils`, `vulkan-radeon` or `vulkan-intel`. A firewall has to let the port in, with ufw for example `sudo ufw allow 5443/tcp`.

The first start unpacks about 230 MB into `~/.net/Droll.Server`. Every new version gets its own folder there, and the old ones can be deleted.

To run it in the background once everything is set up, create `~/.config/systemd/user/droll.service`:

```ini
[Unit]
Description=Droll server

[Service]
ExecStart=%h/.local/bin/droll-server --headless
Restart=on-failure

[Install]
WantedBy=default.target
```

`systemctl --user enable --now droll` starts it, now and at every login. With `loginctl enable-linger` it starts with the computer. Stop it with `systemctl --user stop droll` before you open the terminal UI, because both use the same port.

## GitHub sign in

Only GitHub accounts that have a **verified** email from the allow-list can use the server. GitHub needs to know the app, which takes a minute once:

1. Open [github.com/settings/developers](https://github.com/settings/developers), *OAuth Apps*, and create a new OAuth app.
2. The name and the homepage URL can be anything. The *Authorization callback URL* has to be `http://127.0.0.1/`. Leave *Device Flow* off.
3. Press *Generate a new client secret*. GitHub shows it only once.
4. Copy the client ID and the client secret into the server's settings (press `5`), and add the allowed emails there. They must be listed as verified on [github.com/settings/emails](https://github.com/settings/emails).

The server asks GitHub only for the email addresses and deletes GitHub's access token right after it has read them.

## Start the client

```
dotnet publish Droll.Client -c Release -o <a folder in your PATH>
cd <your project>
droll
```

Or without installing: `dotnet run --project Droll.Client -- <your project>`. `droll --continue` goes on with the last conversation in the folder.

For Linux (x64), make one file that contains .NET, and copy `publish/linux/droll`:

```
dotnet publish Droll.Client -p:PublishProfile=Linux
```

There, `install -Dm755 droll ~/.local/bin/droll` installs it. It needs `icu`, `xdg-open` (package `xdg-utils`) to open the browser, and `wl-copy` (`wl-clipboard`) or `xclip` to copy text.

The first time it asks for the server's address (`localhost`, or the IP address on the server's *Home* page) and shows a fingerprint. Compare it with the *Devices* page of the server, then sign in with GitHub in the browser. After that it connects by itself. For more than one server, choose *Configure servers and agents* on the same page instead.

| | |
| --- | --- |
| `Enter` | Send. While Droll works, the message waits its turn |
| `Shift+Enter`, `Ctrl+J` | New line |
| `Esc` | Stop Droll and its background tasks |
| `Shift+Tab` | Ask before changes, accept edits, or only plan |
| `Ctrl+O` | Show full output, diffs and thoughts |
| `Ctrl+T` | Thinking on or off |
| `@` | Mention a file |
| `/` | Commands, such as `/resume`, `/undo`, `/model`, `/servers`, `/compact`, `/init`. `/help` lists all |

The mouse works in both apps when the terminal supports it. In the client, the wheel scrolls the conversation, and a click on the first line of a thought, a long diff or a command shows all of it. A click also answers a question, or picks from a list. On the server, a click selects and a double click is like `Enter`.

To copy text, drag over it. Two clicks select a word, three a line, and dragging past the edge scrolls. `Shift` with the arrow keys changes the selection, and `Ctrl+C` or the right mouse button copies it. Only the text itself is copied: no borders, line numbers or line breaks that are only there because the window is narrow. Where you type, `Ctrl+A`, `Ctrl+X` and `Ctrl+V` work as usual, and the right mouse button pastes when nothing is selected. Over SSH, copying needs a terminal that supports OSC 52, and only the terminal's own key can paste.

### More than one server

*Configure servers and agents* on the first page, or `/servers` in the chat, shows the servers this computer knows on the left, and the models of the selected one on the right. There, `A` adds one, `S` signs in and `Del` removes it. `Enter` starts a chat with the selected server and the model that is selected for it on the right, where the arrow keys `→` and `←` lead to and from. That server is also the new default, which has the dot and which Droll connects to when it starts. `Space` makes a server the default without leaving the page. `Esc` goes back to the chat with the default server. Every server needs its GitHub sign in set up, and they can all use the same OAuth app.

The models marked as *Agent* can help the one you talk to. At first these are all models of the servers that the chat does not use, and `Space` in the list of models changes it. Models of the chat's own server can help too, but then they take turns on the same GPU, or even have to be loaded again each time.

The model of the chat has two tools for this, and you can also tell it to use them:

- `ask_expert` asks an agent and waits for the answer, for a second opinion or a hard question.
- `start_background_task` gives an agent something to do while the chat goes on, at most three at a time. The result shows up in the conversation when it is ready, and Droll continues with it by itself.

Agents read the project with the same tools as Droll, but they cannot change files or run commands. They only know what they are asked, not the conversation. `Esc` stops Droll and all background tasks.

The client tells the model with every request which agents are there right now, as the only values that the tools accept. An agent on a computer that is off is simply not on the list.

What it may do:

- It reads freely inside the project folder, but nothing outside of it, also not through links.
- It asks before it changes a file, with the diff, and before it runs a command. *Always allow* for a command means exactly that command, until Droll is closed.
- **Commands are not sandboxed.** They run with your rights, so read them before you say yes. `/undo` takes back file changes made with the edit tools, not what commands did.
- `AGENTS.md`, `DROLL.md` or `CLAUDE.md` in the project tells Droll how to work there. `/init` writes one.

Small models get stuck sometimes. The server stops an answer that only repeats itself, and the client lets the model try again, at most three times in a row.

Settings and conversations are in `%LOCALAPPDATA%\Droll.Client`, on Linux in `~/.local/share/Droll.Client`, or in the folder that `DROLL_CLIENT_DATA` names. On Windows the session token is encrypted for your account. On Linux it is not encrypted, but only your account can read the file.

## Lantern.Tui

A component draws itself in `Draw`, with positions relative to its own area, and divides its area among its children in `LayoutChildren`. Colors that its style does not set come from its parent. Only cells that changed are sent to the terminal, so drawing everything for every frame is fine.

```csharp
public class Greeting(string name, string style) : TuiComponent("greeting", style)
{
    public override void Draw(int deltaTicks, IDrawSurface surface)
    {
        var end = surface.DrawText(1, 0, "Hello ");
        surface.DrawText(end, 0, name, "name");
    }

    public override void OnMouse(MouseEvent mouseEvent) => mouseEvent.Handled = mouseEvent.IsClick;
}

var greeting = new Greeting("Ada", "fg-gray name:fg-#ffb454 name:w-bold hover:bg-#303050");
```

A component with others inside lists them in `VisibleChildren` and gives each one a part of its area. It does not draw them, that happens after its own `Draw`.

```csharp
public class Page(TuiComponent header, TuiComponent body) : TuiComponent("page", "")
{
    public override List<TuiComponent> VisibleChildren => [header, body]; // the last one is on top

    protected override void LayoutChildren(Rect area)
    {
        var rows = header.MeasureHeight(area.Width);
        header.Layout(area with { Height = rows });
        body.Layout(area with { Y = area.Y + rows, Height = area.Height - rows });
    }

    // Keys that the component with the focus did not want
    public override void OnKeyPressed(KeyEvent keyEvent) => keyEvent.Handled = keyEvent.Key.Key == ConsoleKey.F5;
}
```

- Every frame goes input, `Update`, `Layout`, `Draw`. The layout starts with the size of the terminal at the root. `Layout(area)` gives a component its area, and `LayoutChildren(area)` passes parts of it on. Without an override, each child gets its `PWidth` and `PHeight` of the whole area.
- `AutoWidth = true` and `AutoHeight = true` make a component as large as its content instead of `PWidth` and `PHeight`, in every panel. The content says how much that is in `MeasureWidth(available)` and `MeasureHeight(width)`.
- Areas are positions on the screen, so start from `area.X` and `area.Y` and not from 0. Drawing is different, there 0, 0 is the corner of the component.
- `ActualRect` is the area without padding and can be used everywhere, also when a key is pressed. `VisibleRect` is the part that the parents do not cut off. A child that gets no area is not shown. `VisualTree.Layout(80, 24)` is enough to check a layout, nothing has to be drawn.
- One component has the focus. A key goes from the root to it (`OnKeyPreview`), to the component itself (`OnFocusedKeyPressed`) and back to the root (`OnKeyPressed`), until one of them sets `Handled`. Other components do not get it. When nothing can have the focus, everything visible gets the key. Nothing inside of a `Disabled` component gets keys, the mouse or the focus. `KeyEvent.Pasted` is true for keys that come faster than anybody types.
- When the component with the focus disappears, the focus goes to what had it before, or to the first one that can have it. `MouseOnly = true` is for things to click or scroll that never take the focus, like a button next to a prompt.

Pages are made of panels. In a `StackPanel`, the children with `AutoHeight` (`AutoWidth` when they are next to each other) come first, and the others share what is left by their percentages:

```csharp
new StackPanel
{
    VisibleChildren =
    {
        new Label { Text = "As high as this text", AutoHeight = true },
        new StackPanel { Orientation = Orientation.Horizontal, PHeight = 75, VisibleChildren = { list, details } },
        new BorderPanel { Title = "Log", PHeight = 25, Child = log },
    },
}
```

A `SwitchPanel` shows one of its children at a time, at first the first one. `Switch` takes the id of another one and returns it, or null when there is none with that id:

```csharp
var pages = new SwitchPanel { Children = { new Table<Song>("songs", ...), new Form("settings", ...) } };
pages.Switch("settings");
```

`VisualTree.Show` opens something over the page, from any handler:

```csharp
var dialog = new Dialog("Delete model", "border-rounded") { Child = new Label { Text = "It has to be downloaded again then." } };
dialog.AddButton("Cancel");
dialog.AddButton("Delete", () => Delete(model));
app.VisualTree.Show(dialog);
```

- A `Dialog` is in the middle of the screen, and nothing behind it can be used until it closes. Every button closes it before it runs its command, and the first one has the focus. `Escape` and `Ctrl+C` close it too, unless its `OnKey` uses them for something else.
- A `Popup` belongs to another component, its anchor: `new Popup(button) { Child = ... }`. It is below that component, or above it when it only fits there or with `Above = true`, and a click somewhere else closes it. It is as wide as the anchor, or as its content with `AutoWidth`. It leaves the focus where it is when its content is `MouseOnly`, like suggestions while somebody types.
- Both are as high as their content, up to `PHeight` of the screen, and with `AutoWidth` as wide as it, up to `PWidth`. They have the colors of the root unless their style says something else.

Events come in on their own thread, and the app handles them on its thread, between two frames. So handlers can change components without locks, and nothing is lost while a frame takes long. To add events of your own, write an `IEventSource`:

```csharp
class Countdown(DateTime end) : IEventSource
{
    private int _shown = -1;

    // Called all the time by the event loop, so it must not wait
    public bool TryRead([NotNullWhen(true)] out EventBase? next)
    {
        var days = (end - DateTime.Now).Days;
        next = days != _shown ? new DaysLeft(days) : null;
        _shown = days;
        return next != null;
    }
}

class DaysLeft(int days) : EventBase
{
    public int Days => days;
    public override bool Replaces(EventBase previous) => previous is DaysLeft;
}

app.EventLoop.AddAndBegin(new Countdown(christmas));
app.OnEvent = e => { if (e is DaysLeft left) label.Text = $"{left.Days} days"; };
```

- Events are handled in the order they came, and all of them are kept. The exception is an event that `Replaces` the one before it from the same source while that still waits: only the latest size of the window and position of the pointer count.
- When `Limit` events of a source wait, the event loop does not ask it for more until the app has handled some. Other sources go on meanwhile. So the console keeps the rest of a large paste, and many posted actions do not hold up the keys.
- A source that has to open something first does it in `Begin`, and closes it in `End`. `AddAndBegin` calls `Begin` at once, and all sources end when the app stops. Sources can be added before `Run` or while the app runs.
- Keys and the mouse are one source, because their order matters. The size of the window and `TuiApp.Post` are the others.

More about the components:

- Components do not choose colors. They draw with names for the parts and states that they have, like `name` above, and whoever creates them sets how those look. `DrawText`, `DrawGauge`, `TextSpan`, `TextLine` and the columns of a `Table` take such a specifier, or several like `"selected name"`, where the first one that sets something counts.

- `Markdown` shows formatted text, also while it still arrives (`Append`). Its parts are styled by name: `heading:fg-#ffb454 code:bg-#161b2d`. `MarkdownStyle` lists them.
- `ScrollPanel` puts children of any height (`MeasureHeight`) below each other and scrolls them, also to the one that gets the focus. `FollowNewContentPanel` does the same and stays at the end while content is added, until the user scrolls up. Both have `ScrollPanelBase`. `LineView` is the base for other blocks of formatted text, `TextView` shows rows that a function returns, and `Canvas` draws with a function.
- Text in a `Label`, `Markdown` or any other `LineView` can be selected and copied, across everything in a `ScrollPanel` or `FollowNewContentPanel`. Text boxes have their own selection. `TextBox` has as many rows as its text needs, and `SingleLineTextBox` scrolls sideways. What is drawn in a `Canvas` or a border cannot be selected. `TextSpan.Decoration` marks what is only there for the looks and is not copied, and `TextSpan.Clip` shortens a text but copies all of it. The selection looks like `selection:bg-#2f5c9c` says. `TuiApp.OnCopied` tells when something was copied, and `Clipboard` is there for everything else.
- `Table` and `Form` show rows to choose from and values to edit, `ChoiceList` is a table without a header for menus, where one click is enough and the arrow keys go around, `TabBar` switches between pages (pass it the keys that nothing else used with `TrySelect`, for the numbers and `F1` to `F12`), `MinimumSizePanel` asks for a larger window, and `Notice` shows a message that goes away by itself. `ListView` is the base of everything with items to choose from: it selects with the keys and the mouse, and scrolls with the wheel. Components that are pressed have `ButtonBase`, and ones that only show a short text `TextComponent`.
- `Animation` moves by itself. It draws its `Layers` on top of each other, the first one at the back, and is `Rows` high with `AutoHeight`. The layers are in `Lantern.Tui.Animations`:

  ```csharp
  new Animation("banner", "left:fg-#ff6a3d right:fg-#ff9e5e light:fg-#ffe29a rain:fg-#4a567a")
  {
      Rows = 8,
      Layers = { new Rain(), new ShiningArtLayer(logo) { Top = 1 } },
  }

  class Rain : ParticleLayer
  {
      protected override int CountIn(Size area) => area.Width * area.Height / 20;
      protected override Particle Create(Size area) => new Drop { X = Random.Shared.Next(area.Width), Y = Random.Shared.Next(area.Height) };
      protected override Particle CreateReplacement(Size area) => new Drop { X = Random.Shared.Next(area.Width) };
  }

  class Drop : Particle
  {
      public override void Move(double seconds) => Y += 12 * seconds;
      public override void Draw(IDrawSurface surface, double time) => surface.DrawText((int)X, (int)Y, "│", "rain");
  }
  ```

  `ArtLayer` shows lines of text in the middle, styled by `art`, and lets what is behind it through the spaces. `ShiningArtLayer` does the same with a light that moves over the colors `left` to `right`. A `ParticleLayer` replaces a particle when it `IsGone`, which is when it leaves the area, unless the particle overrides that. `DrawingLayer` draws with a function that gets the seconds since the start, and `AnimationLayer` is the base for everything else.
- `TuiApp.Post` runs something on the thread of the app, for results of background work. Anything in `Workers` that fails ends the app, unless `Workers.OnError` handles it. `Post` never waits, so whoever posts faster than the app can handle has to slow down by itself.
- Styles can depend on the state: `fg-gray hover:bg-#303050 focus:fg-cyan disabled:w-dim`. `hover` applies to the component under the pointer and the ones around it, and where `focus` sets the same thing, `focus` counts. In an `OptionsList` it is for the option under the pointer, and the scroll panels have `thumb-hover`. Components that draw rows themselves find the pointer in `Pointer`.
- `Ctrl+C` copies what is selected. Without a selection it goes to the components, and quits the app when none of them handles it.
- `OnMouse` is called for the component under the pointer first, then for its parents until one sets `Handled`. `TuiApp.MouseActive` tells whether the terminal reports the mouse, and `TuiApp.UseMouse` turns it off.

`dotnet run --project Lantern.Tui.Demo` shows all components.

## API

The server speaks the OpenAI chat completions format, so existing libraries work once they have a token and trust the certificate.

| | |
| --- | --- |
| `GET /health` | No sign in needed |
| `GET /auth/config` | No sign in needed. What a client needs to sign in |
| `POST /auth/github` | No sign in needed. Trades a GitHub authorization code for a session token |
| `POST /auth/logout` | Ends the session |
| `GET /v1/models` | Installed models |
| `POST /v1/chat/completions` | Chat, with `stream`, `tools`, `tool_choice`, `response_format`, `stop`, ... |

Differences worth knowing:

- **Tools run on the client.** The server only returns what the model wants to call.
- Tool arguments always fit the schema of the tool, because a grammar restricts what the model can write. It covers types, required properties, enums and nesting, but not `pattern` or number and length limits. An answer that ends with `finish_reason: "length"` can contain an unfinished call. An answer that only repeats itself also ends that way, before it reaches the limit.
- `reasoning_content` carries what a model thinks. Send it back with the assistant message, then the server does not have to read the conversation again. `reasoning_effort: "none"` turns thinking off.
- While the prompt is read, the stream contains comments such as `: prompt 512/2048`.
- `usage.prompt_tokens_details.cached_tokens` tells how much of the conversation was still in memory.

### Signing in from a client

`Droll.Client/Connection` does all of this and can serve as an example.

1. Connect to `GET /auth/config`. The certificate is self-signed, so accept it for this one request, compute the SHA-256 of the certificate **the connection actually used**, show it, and let the user compare it with the *Devices* page. From then on accept only this certificate.
2. Create a random `secret` (32 bytes, base64url) and listen on `http://127.0.0.1:<any free port>/`.
3. Make the [PKCE](https://datatracker.ietf.org/doc/html/rfc7636) values, with the fingerprint from step 1 as upper case hex:

   ```
   code_verifier  = base64url(sha256(secret + "." + fingerprint))
   code_challenge = base64url(sha256(code_verifier))
   ```
4. Open `https://github.com/login/oauth/authorize` in the browser with `client_id` (`github_client_id` from step 1), `redirect_uri`, `scope=user:email`, a random `state`, `code_challenge` and `code_challenge_method=S256`. Build this address into the client, never take it from a server.
5. Check `state` on the redirect and send `{"code", "secret", "redirect_uri", "device"}` to `POST /auth/github`. Send the `secret`, not the `code_verifier`.
6. Use the `access_token` as `Authorization: Bearer ...`.

This ties the sign in to the certificate. The server makes the `code_verifier` itself, from the secret and its own certificate. When the client saw a different one, the verifier does not match and GitHub refuses the code, so nobody in between can pass the sign in along. The server stores only a hash of the session token, and sessions can be ended on the *Devices* page.

## Tests

```
dotnet test Droll.Tests
dotnet test Lantern.Tui.Tests
```

Tests that run a real model are skipped unless `DROLL_TEST_MODEL` is the path of a GGUF file. A small model that can think, such as Qwen3 0.6B, is enough.
