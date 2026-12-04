using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

public partial class BenchmarkScreen
{
    private void BuildInterface()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        var root = new Control { Name = "Interface", Theme = HonorTheme.Create() };
        layer.AddChild(root);
        var design = UiLayout.Design(root);
        UiLayout.Panel(design, "Header", new Rect2(48, 32, 1824, 110));
        UiLayout.Place(design, UiLayout.Text(L.Text("Performance benchmark"), 32, heading: true), new Rect2(76, 44, 1450, 44));
        UiLayout.Place(design, UiLayout.Text(L.Text("Combat benchmark · real weapon skills · about 45 seconds"), 20, HonorTheme.Muted), new Rect2(76, 92, 1400, 32));
        var back = UiLayout.Button(L.Text("Back"), ReturnToMenu);
        back.Name = "Back";
        UiLayout.Place(design, back, new Rect2(1660, 60, 180, 52));

        _profile = UiLayout.Place(design, new OptionButton { Name = "Profile" }, new Rect2(76, 166, 1000, 52));
        _profile.AddItem(L.Text("Standard · 6 / 18 / 36 combatants"));
        _profile.AddItem(L.Text("Stress · 36 / 72 / 108 combatants"));
        _profile.ItemSelected += selected =>
        {
            if (!Running)
            {
                _loads = selected == 1 ? StressLoads : StandardLoads;
                _world.SetLoad(_loads[0]);
            }
        };

        var panel = UiLayout.Panel(design, "Metrics", new Rect2(1230, 166, 642, 860));
        _status = UiLayout.Place(panel, UiLayout.Text(L.Text("Ready to run"), 22, HonorTheme.Brass), new Rect2(24, 18, 594, 66));
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _progress = UiLayout.Place(panel, new ProgressBar { Name = "Progress", ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(24, 92, 594, 12));
        _live = UiLayout.Place(panel, UiLayout.Text("", 21), new Rect2(24, 116, 594, 100));
        UiLayout.Place(panel, UiLayout.Text(L.Text("Frame time · 0–100 ms · lines: 60 / 30 FPS"), 18, HonorTheme.Muted), new Rect2(24, 224, 594, 32));
        _graph = UiLayout.Place(panel, new FrameTimeGraph { MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(24, 264, 594, 110));
        _summary = UiLayout.Place(panel, new RichTextLabel { Name = "Results", ScrollActive = true, BbcodeEnabled = false }, new Rect2(24, 394, 594, 336));
        _report = UiLayout.Place(panel, UiLayout.Text("", 18, HonorTheme.Muted), new Rect2(24, 744, 594, 88));
        _report.AutowrapMode = TextServer.AutowrapMode.WordSmart;

        var help = UiLayout.Panel(design, "Instructions", new Rect2(48, 786, 1154, 240));
        var instructions = UiLayout.Place(help, UiLayout.Text(L.Text("Game enemies with swords, bows and wands; primary and secondary skills, real shadows.\nEach stage: 5s warm-up + 10s measurement. Stops after 3s below 10 FPS or a 1s frame.\nVSync is temporarily off; FPS is capped at 240. Settings are restored after the test.\nKeep the game in the foreground. Reports stay on this PC."), 20), new Rect2(24, 12, 1106, 136));
        instructions.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _start = UiLayout.Place(help, UiLayout.Button(L.Text("Run benchmark"), StartRun, true), new Rect2(24, 164, 340, 52));
        _start.Name = "Run";
        _stop = UiLayout.Place(help, UiLayout.Button(L.Text("Stop"), () => Finish(false, "Benchmark stopped")), new Rect2(384, 164, 220, 52));
        _stop.Name = "Stop";
        _stop.Disabled = true;
        _folder = UiLayout.Place(help, UiLayout.Button(L.Text("Open report folder"), () => OS.ShellOpen(ProjectSettings.GlobalizePath("user://benchmarks"))), new Rect2(624, 164, 506, 52));
        _folder.Disabled = true;
        _start.GrabFocus();
    }
}
