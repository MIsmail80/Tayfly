# Tayfly

Point at any word on the screen, in any program, and see its translation next to the mouse.
A desktop version of the idea behind the [TransOver](https://chromewebstore.google.com/detail/transover/aggiiclaiamajehmlfpkjmlbadmkledi) Chrome extension.

<a href="https://apps.microsoft.com/detail/9PJBN1LKLZXB"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Get it from Microsoft" width="200"></a>

Free, for Windows 10 (version 2004 or later) and Windows 11, 64-bit.

![The popup](docs/popup.png)

![The settings](docs/settings.png)

## Use

On the first run, agree that the text is sent to Google Translate, then choose **Translate into**; every change is saved at once. Closing the window keeps the app running in the tray (behind the arrow next to the clock):

- left click: "Type and translate"
- right click: menu (disable, settings, exit)

Select text and rest the mouse on it to translate the whole selection.
Settings are stored in `%APPDATA%\Tayfly\settings.json`, errors in `errors.log` next to it (the Microsoft Store version has a private copy of this folder).

## Build

Needs the .NET 10 SDK.

    dotnet test tests/Tayfly.Tests
    dotnet publish src/Tayfly -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/win-x64

For macOS or Linux use `-f net10.0 -r osx-arm64` or `-r linux-x64`.

The Microsoft Store package is built with `packaging/build.ps1`; its logos come from `packaging/make-assets.ps1`.

## How it works

| Part | File |
|---|---|
| When to translate (delay, click, keys) | `src/Tayfly/HoverController.cs` |
| Exact text from browsers, Office, ... (UI Automation) | `Platform/Windows/UiaText.cs` |
| Everything else: images, Electron programs, games (Windows OCR) | `Platform/Windows/ScreenOcr.cs` |
| Google Translate client | `Core/Translator.cs` |
| Windows and popup | `UI/` |

To support another OS, implement `Platform/IPlatform.cs`.

## Limits

- **macOS and Linux:** only "Type and translate" so far; `FallbackPlatform` has no hover support.
- **OCR languages:** Windows reads only the languages installed under Settings > Time & language. Add the language there to read, for example, Russian text in images.
- **Google Translate:** the app uses the same free, unofficial addresses as the extension. Google can limit or change them at any time.
- **Privacy:** every word the mouse rests on is sent to Google. Password fields are skipped. Use "Don't translate words in these apps" for sensitive programs.

## Privacy

See [PRIVACY.md](PRIVACY.md).

## Fonts

Figtree and IBM Plex Sans Arabic, under the SIL Open Font License (texts in `src/Tayfly/Assets/Fonts`).

## License

MIT, see [LICENSE](LICENSE). The fonts have their own license, see above.
