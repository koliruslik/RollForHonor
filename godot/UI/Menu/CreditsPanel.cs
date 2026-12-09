using System;
using System.Text;
using System.Text.Json;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Menu;

/// <summary>Displays shipped author, model provenance, license and contact links.</summary>
public partial class CreditsPanel : Control
{
    /// <summary>Raised after the credits close.</summary>
    public event Action Closed;

    /// <inheritdoc />
    public override void _Ready()
    {
        Theme = HonorTheme.Create();
        var design = UiLayout.Design(this);
        UiLayout.Place(design, new ColorRect { Color = new Color(0.01f, 0.015f, 0.02f, 0.97f) }, new Rect2(0, 0, 1920, 1080));
        var panel = UiLayout.Panel(design, "Panel", new Rect2(370, 90, 1180, 900));
        UiLayout.Place(panel, UiLayout.Text("Credits", 36, heading: true), new Rect2(40, 24, 1000, 60));
        UiLayout.Place(panel, UiLayout.CloseButton(Close), new Rect2(1090, 30, 40, 40));
        var body = UiLayout.Place(panel, new RichTextLabel { Name = "Authors", BbcodeEnabled = true }, new Rect2(40, 110, 1100, 680));
        body.AddThemeFontSizeOverride("normal_font_size", 23);
        body.MetaClicked += link => OS.ShellOpen(link.AsString());
        L.OnChanged(body, () => body.Text = BuildText());
        UiLayout.Place(panel, UiLayout.Button("Back", Close), new Rect2(900, 820, 230, 48));
        Hide();
    }

    /// <summary>Shows the credits and focuses the close control.</summary>
    public void Open()
    {
        Show();
        GetNode<Button>("Design/Panel/Close").GrabFocus();
    }

    /// <summary>Closes the credits and returns focus to the owning menu.</summary>
    public void Close()
    {
        Hide();
        Closed?.Invoke();
    }

    private static string BuildText()
    {
        using var data = JsonDocument.Parse(FileAccess.GetFileAsString("res://Content/credits.json"));
        var root = data.RootElement;
        var text = new StringBuilder();
        text.AppendLine("[b]ROLL FOR HONOR[/b]\n");
        text.AppendLine(L.Text("Development") + ": " + root.GetProperty("developer").GetString());
        var contact = root.GetProperty("contact").GetString();
        text.AppendLine($"{L.Text("Contact")}: [url=mailto:{contact}]{contact}[/url]\n");
        text.AppendLine("[b]" + L.Text("3D models and animations") + "[/b]\n");
        foreach (var model in root.GetProperty("models").EnumerateArray())
        {
            text.AppendLine($"[b]{model.GetProperty("author").GetString()}[/b] — {L.Text(model.GetProperty("assets").GetString())}");
            var source = model.GetProperty("source").GetString();
            text.AppendLine($"[url={source}]{source}[/url]");
            var license = model.GetProperty("license_url").GetString();
            text.AppendLine($"[url={license}]{model.GetProperty("license").GetString()}[/url]\n");
        }
        text.AppendLine("Godot Engine — [url=https://godotengine.org/license/]MIT License[/url]");
        return text.ToString();
    }
}
