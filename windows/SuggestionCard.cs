using System.Text.RegularExpressions;

namespace Safetyper.Windows;

internal sealed class SuggestionCard : Form
{
    private readonly Label sentence = new() { AutoSize = true, MaximumSize = new Size(360, 0) };
    private readonly Label words = new()
    {
        AutoSize = true, MaximumSize = new Size(360, 0), ForeColor = Color.FromArgb(14, 104, 80),
    };
    private readonly Button accept = new() { AutoSize = true, FlatStyle = FlatStyle.Flat };

    public SuggestionCard(Action apply)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.FromArgb(27, 52, 55);
        Padding = new Padding(1);
        TopMost = true;
        Font = new Font("Segoe UI", 10);
        AccessibleName = "Safetyper correction suggestion";
        var content = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(13, 10, 13, 10),
            BackColor = Color.FromArgb(249, 252, 250),
            ForeColor = Color.FromArgb(27, 52, 55),
        };
        sentence.Font = new Font(Font, FontStyle.Bold);
        accept.Margin = new Padding(3, 7, 3, 0);
        accept.Click += (_, _) => apply();
        content.Controls.AddRange([sentence, words, accept]);
        Controls.Add(content);
    }

    protected override bool ShowWithoutActivation => true;

    protected override void WndProc(ref Message message)
    {
        const int MouseActivate = 0x0021;
        const int NoActivate = 3;
        if (message.Msg == MouseActivate)
        {
            message.Result = new IntPtr(NoActivate);
            return;
        }
        base.WndProc(ref message);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int NoActivate = 0x08000000;
            const int ToolWindow = 0x00000080;
            var parameters = base.CreateParams;
            parameters.ExStyle |= NoActivate | ToolWindow;
            return parameters;
        }
    }

    public void Render(IntPtr window, string original, string corrected, bool ready)
    {
        sentence.Text = corrected.Length <= 220 ? corrected : corrected[..220] + "…";
        words.Visible = ready;
        words.Text = ready ? WordCorrections.Describe(original, corrected) : "";
        accept.Text = ready ? "Apply  ·  Ctrl+Alt+Shift+G" : "Checking sentence…";
        accept.Enabled = ready;
        var screen = Screen.FromHandle(window).WorkingArea;
        var size = GetPreferredSize(Size.Empty);
        Location = new Point(screen.Right - size.Width - 20, screen.Bottom - size.Height - 20);
        if (!Visible)
            Show();
    }
}

internal static class WordCorrections
{
    private static readonly Regex Words = new(@"\p{L}+(?:['’]\p{L}+)*");
    private static readonly Regex Tokens = new(@"\p{L}+(?:['’]\p{L}+)*|[^\s]");
    private static readonly Dictionary<string, string> Typos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["teh"] = "the",
        ["adn"] = "and",
        ["recieve"] = "receive",
        ["recieved"] = "received",
        ["seperate"] = "separate",
        ["definately"] = "definitely",
        ["becuase"] = "because",
        ["tommorow"] = "tomorrow",
        ["speell"] = "spell",
    };

    public static string Correct(string text) => Words.Replace(text, word =>
    {
        var written = word.Value;
        if (!Typos.TryGetValue(written, out var correction))
            return written;
        if (written.All(char.IsUpper))
            return correction.ToUpperInvariant();
        if (written.Skip(1).Any(char.IsUpper))
            return written;
        return char.IsUpper(written[0]) ? char.ToUpperInvariant(correction[0]) + correction[1..] : correction;
    });

    public static string Describe(string original, string corrected)
    {
        var before = Tokens.Matches(original);
        var after = Tokens.Matches(corrected);
        var matches = new int[before.Count + 1, after.Count + 1];
        for (var i = before.Count - 1; i >= 0; i--)
            for (var j = after.Count - 1; j >= 0; j--)
                matches[i, j] = before[i].Value == after[j].Value
                    ? matches[i + 1, j + 1] + 1
                    : Math.Max(matches[i + 1, j], matches[i, j + 1]);

        var changes = new List<string>();
        var removed = new List<string>();
        var added = new List<string>();
        var left = 0;
        var right = 0;
        while (left < before.Count || right < after.Count)
        {
            if (left < before.Count && right < after.Count && before[left].Value == after[right].Value)
            {
                AddChange();
                left++;
                right++;
            }
            else if (left < before.Count && (right == after.Count || matches[left + 1, right] >= matches[left, right + 1]))
                removed.Add(before[left++].Value);
            else
                added.Add(after[right++].Value);
        }
        AddChange();
        if (changes.Count == 0)
            return "Spacing updated";

        var summary = string.Join("  ·  ", changes.Take(4));
        return summary.Length > 140 ? summary[..140] + "…" : summary + (changes.Count > 4 ? "  …" : "");

        void AddChange()
        {
            if (removed.Count == 0 && added.Count == 0)
                return;
            var oldWords = string.Join(' ', removed);
            var newWords = string.Join(' ', added);
            changes.Add(removed.Count == 0 ? $"+ {newWords}" :
                added.Count == 0 ? $"− {oldWords}" : $"{oldWords} → {newWords}");
            removed.Clear();
            added.Clear();
        }
    }
}
