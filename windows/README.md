# Safetyper for Windows

## Install on Windows

Run `Safetyper-Setup-<version>-win-x64.exe` on Windows 10 (build 19041 or later) or Windows 11. The installer includes the .NET runtime, installs for your Windows account, and creates a **Safetyper** shortcut in Start. You can choose the destination folder and optionally select **Start Safetyper when I sign in**. Safetyper starts paused until you enable it from the tray.

Run a newer installer to upgrade. Close the Safetyper tray app first. The installer replaces application files while keeping the settings in `%LOCALAPPDATA%\Safetyper\writing-modes.json`. Uninstall through **Settings → Apps → Installed apps**. Your settings are retained if you reinstall.

## Build from source

Safetyper checks the line you’re typing after a short pause. Natural chat and prompt drafts stay quiet. When a change improves spelling, grammar, or clarity, Safetyper offers one rewrite that preserves your meaning and tone. It suppresses suggestions that change protected names, numbers, links, handles, or inline code.

- **Tab** accepts the visible suggestion. Continue typing or press **Esc** to clear it.
- **Ctrl+Z** restores the original text in one step immediately after acceptance.
- Clicking the suggestion or pressing **Ctrl+Alt+Shift+G** also accepts it.

From the repository root, start the companion with the .NET 8 SDK:

```powershell
dotnet run --project windows/Safetyper.Windows.csproj
```

Select **Enable Safetyper** from the tray menu. Add `-- --enable` to start enabled.

To build the installer, install Inno Setup and run:

```powershell
.\windows\installer\Build-Installer.ps1
```

The script publishes a self-contained x64 Release build and writes the installer and its SHA-256 digest to the console. The default artifact directory is `windows\bin\installer`. Use `-Compiler` to point to `ISCC.exe` or `-OutputDirectory` to select another directory.

## Writing modes

Focus an editor, then open **Writing modes** from the Safetyper tray icon. Set a mode for the app or for the current site in Chrome and Edge:

- **Live** offers rewrites as you type and allows selection rewrites.
- **Shortcut only** checks text only when you request a selection rewrite.
- **Off** blocks both kinds of rewrite.

The stricter rule wins when an app and a site both have a mode. The app pauses rewriting in that browser when a site rule exists and the current site address cannot be verified. Rules are saved locally.

**Local only** can be enabled independently for a site in its writing-mode submenu. Requests for that site use Qwen even if Gemini or Groq is selected globally. If Qwen is unavailable, the request fails locally.

## Nearby context

Turn on **Use nearby lines for context** from the tray to help Safetyper understand references in multiline drafts. It can include the line immediately above and below your edit, up to 240 characters per line, from the same field. Safetyper still suggests a replacement for only the edited line. The setting starts off and applies to live rewrites. Selection rewrites send only the selected text.

If Gemini or Groq is selected, turning this on also sends those neighboring lines to that provider. Your app and site writing modes still apply.

## Rewrite a selection

Select up to 1,200 characters and press **Ctrl+Shift+F8**. Safetyper offers one rewrite for that selection and preserves its line breaks. Press **Tab** to apply or **Esc** to dismiss. Changing the selection or moving to another field cancels the suggestion. The editor must expose a readable selection and a writable text value through Windows UI Automation.

## Personal dictionary

Open **Personal dictionary** in the tray and enter one name, acronym, or phrase per line. Safetyper can polish the surrounding text while preserving those terms exactly as typed. The dictionary is saved locally. Only matching spellings already in the current draft are included in requests to the rewrite provider.

## Suggestion timing

Choose **While typing**, **After a longer pause**, or **After sentence punctuation** from the tray. Esc dismisses a live rewrite. Small punctuation, case, or spacing edits to that line keep it dismissed. You can request a selection rewrite in any timing mode.

## Gmail email actions

Turn on **Suggest email actions in Gmail** in the tray. When Safetyper recognizes notes for an email, it offers **Draft this email**. When it recognizes an unfinished email with clear guidance for the remaining text, it offers **Finish this email**. Ordinary prose gets the usual one-line rewrite when it needs one.

Click the action to fill the compose body. Use **Ctrl+Z** to restore the original. Safetyper checks that the same draft is still active and leaves sending to you. This first version uses plain-text Gmail draft bodies, up to 1,200 characters. Enabling it allows the selected provider to review the whole draft body. Existing **Off**, **Shortcut only**, and **Local only** rules still apply.

## Writing commands

Press **Ctrl+Shift+F9** in a supported editor to open the command menu. Choose **Polish message**, **Draft email**, **Improve AI prompt**, or **Organize notes**. The command uses your selection, or the current field if nothing is selected, up to 1,200 characters. Safetyper sends that text to your active provider only after you choose the command.

The result appears as a preview. Press **Tab** or click the preview to apply it. Press **Esc** to close the menu or dismiss the preview. The same app and site modes apply, including **Local only**.

## Rewrite provider

Choose **Automatic**, **Local**, **Gemini**, or **Groq** from the tray. The menu shows the provider for the current app or site. The tooltip reports provider timeouts and rate limits. Safetyper waits before submitting more requests to a provider that rate-limited it.

Local uses Qwen at `http://localhost:3002/v1/chat/completions`. Set `SAFETYPER_GEMINI_API_KEY` for Gemini Flash-Lite or `SAFETYPER_GROQ_API_KEY` for Groq’s `openai/gpt-oss-20b`. Automatic chooses Gemini when its key is present, then Groq, then Qwen.

Supported editors expose a writable Windows UI Automation Value pattern or an editable Text pattern. Safetyper skips password fields and verifies that the original field still has focus and the same text before applying. The suggestion appears near the caret or next to the field if the editor cannot report a caret position. In recognized rich-text composers, Safetyper attempts a small range edit. It leaves the rewrite unapplied if it cannot verify the range or if it crosses a link or mixed formatting. Safetyper uses the editor’s undo history when possible. For direct value updates in other editors, it can restore the last rewrite while focus and text still match.
