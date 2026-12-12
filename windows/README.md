# Safetyper for Windows

Safetyper checks the line you’re typing after a short pause. Natural chat and prompt drafts stay quiet. When a change improves spelling, grammar, or clarity, Safetyper offers one rewrite that preserves your meaning and tone. It suppresses suggestions that change protected names, numbers, links, handles, or inline code. The suggestion appears near the caret. Click it or press **Ctrl+Alt+Shift+G** to apply it. Continuing to type clears it.

From the repository root, start the companion with the .NET 8 SDK:

```powershell
dotnet run --project windows/Safetyper.Windows.csproj
```

Enable live correction from the Safetyper tray menu. Add `-- --enable` to start with live correction enabled.

By default the companion uses your local Qwen endpoint at `http://localhost:3002/v1/chat/completions`. To test Groq, set `SAFETYPER_GROQ_API_KEY` in the launching process environment. When set, the companion sends the edited line to Groq’s `openai/gpt-oss-20b` and uses that response. Clear the variable and restart to return to the local model.

Supported editors expose a writable Windows UI Automation Value pattern or an editable Text pattern. Safetyper skips password fields and verifies that the original field still has focus and the same text before applying. If the editor cannot report a caret position, the suggestion appears next to the field. Caret and undo behavior depend on the editor.
