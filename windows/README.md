# Safetyper for Windows

Safetyper checks the end of the focused field after a short typing pause. It shows the corrected sentence and a compact list of word and punctuation changes in a card that leaves focus in your editor. Common English typos can appear as suggestions immediately after the debounce while Qwen checks the sentence.

From the repository root, start it with the .NET 8 SDK:

```powershell
dotnet run --project windows/Safetyper.Windows.csproj
```

Enable live correction from the Safetyper tray menu. You can also add `-- --enable` to the command to start with live correction enabled. Click **Apply** or press **Ctrl+Alt+Shift+G** to accept the current suggestion. The card clears when the focused field or its text changes.

Safetyper connects to `http://localhost:3002/v1/chat/completions` using `qwen3-30b-a3b-thinking` and the API key `local`. It streams answer text and waits for the model to finish before making the sentence correction available to apply.

Supported editors expose a writable Windows UI Automation Value pattern or an editable Text pattern on an edit or document control. Safetyper verifies the field after applying a correction. If the app leaves the value untouched, Safetyper can use its Text pattern to select and replace the sentence while the same field still has focus. Caret and undo behavior depend on the editor.

Safetyper skips password fields. Compose at the end of the field, since it checks the last sentence or fragment. Keep focus in the editor while accepting a suggestion.
