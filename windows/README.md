# Safetyper for Windows

Safetyper checks the line you’re typing after a short pause. Natural chat and prompt drafts stay quiet. When a change improves spelling, grammar, or clarity, Safetyper offers one rewrite that preserves your meaning and tone. It suppresses suggestions that change protected names, numbers, links, handles, or inline code.

- **Tab** accepts the visible suggestion. Continue typing or press **Esc** to clear it.
- **Ctrl+Z** restores the original text in one step immediately after acceptance.
- Clicking the suggestion or pressing **Ctrl+Alt+Shift+G** also accepts it.

From the repository root, start the companion with the .NET 8 SDK:

```powershell
dotnet run --project windows/Safetyper.Windows.csproj
```

Enable live correction from the Safetyper tray menu. Add `-- --enable` to start with live correction enabled.

By default the companion uses your local Qwen endpoint at `http://localhost:3002/v1/chat/completions`. To test Groq, set `SAFETYPER_GROQ_API_KEY` in the launching process environment. When set, the companion sends the edited line to Groq’s `openai/gpt-oss-20b` and uses that response. Clear the variable and restart to return to the local model.

Supported editors expose a writable Windows UI Automation Value pattern or an editable Text pattern. Safetyper skips password fields and verifies that the original field still has focus and the same text before applying. The suggestion appears near the caret or next to the field if the editor cannot report a caret position. Safetyper uses the editor’s undo history when possible. For direct value updates, it can restore the last rewrite while focus and text still match.
