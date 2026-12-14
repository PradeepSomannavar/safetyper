# Safetyper for Windows

Safetyper checks the line you’re typing after a short pause. Natural chat and prompt drafts stay quiet. When a change improves spelling, grammar, or clarity, Safetyper offers one rewrite that preserves your meaning and tone. It suppresses suggestions that change protected names, numbers, links, handles, or inline code.

- **Tab** accepts the visible suggestion. Continue typing or press **Esc** to clear it.
- **Ctrl+Z** restores the original text in one step immediately after acceptance.
- Clicking the suggestion or pressing **Ctrl+Alt+Shift+G** also accepts it.

From the repository root, start the companion with the .NET 8 SDK:

```powershell
dotnet run --project windows/Safetyper.Windows.csproj
```

Select **Enable Safetyper** from the tray menu. Add `-- --enable` to start enabled.

## Writing modes

Focus an editor, then open **Writing modes** from the Safetyper tray icon. Set a mode for the app or for the current site in Chrome and Edge:

- **Live** offers rewrites as you type and allows selection rewrites.
- **Shortcut only** checks text only when you request a selection rewrite.
- **Off** blocks both kinds of rewrite.

The stricter rule wins when an app and a site both have a mode. The app pauses rewriting in that browser when a site rule exists and the current site address cannot be verified. Rules are saved locally.

## Rewrite a selection

Select up to 1,200 characters and press **Ctrl+Shift+F8**. Safetyper offers one rewrite for that selection and preserves its line breaks. Press **Tab** to apply or **Esc** to dismiss. Changing the selection or moving to another field cancels the suggestion. The editor must expose a readable selection and a writable text value through Windows UI Automation.

The companion uses the local Qwen endpoint at `http://localhost:3002/v1/chat/completions` by default. To use Gemini Flash-Lite, set `SAFETYPER_GEMINI_API_KEY` in the launching process environment. To use Groq’s `openai/gpt-oss-20b`, set `SAFETYPER_GROQ_API_KEY`. Gemini takes precedence if both keys are present. With a cloud provider selected, Safetyper sends the edited line to that provider. Clear both variables and restart to use Qwen again.

Supported editors expose a writable Windows UI Automation Value pattern or an editable Text pattern. Safetyper skips password fields and verifies that the original field still has focus and the same text before applying. The suggestion appears near the caret or next to the field if the editor cannot report a caret position. Safetyper uses the editor’s undo history when possible. For direct value updates, it can restore the last rewrite while focus and text still match.
