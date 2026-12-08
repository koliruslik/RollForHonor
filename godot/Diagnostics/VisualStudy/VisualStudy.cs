using System;
using System.Collections.Generic;
using Godot;
using RollForHonor.Godot.UI.Common;

namespace RollForHonor.Godot.Diagnostics.VisualStudy;

/// <summary>Hosts isolated, bilingual art-direction comparisons using original procedural assets and sample item values.</summary>
public partial class VisualStudy : Control
{
    /// <summary>Gets or sets the initial gallery: zero for cards, one for equipment, two for characters.</summary>
    [Export]
    public int Gallery { get; set; }

    private static readonly Color[] RarityColors = [new("bcc5c5"), new("82b990"), new("78a9d6"), new("b095d9"), new("dbb15c")];
    private static readonly string[] Kinds = ["sword", "bow", "armor", "wand", "helmet"];
    private readonly List<(Node3D Model, int Kind)> _actors = [];
    private Control _design;
    private float _time;
    private int _motion;
    private bool _uk = true;
    private bool _turn = true;

    /// <inheritdoc />
    public override void _Ready()
    {
        Theme = HonorTheme.Create();
        _uk = TranslationServer.GetLocale().StartsWith("uk", StringComparison.Ordinal);
        Rebuild();
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        _time += (float)delta;
        foreach (var actor in _actors)
        {
            if (actor.Kind >= 0)
            {
                StudyModels.Animate(actor.Model, actor.Kind, _time, _motion);
            }

            if (_turn)
            {
                actor.Model.Rotation = new(0, MathF.Sin(_time * 0.3f) * 0.55f + 0.3f, 0);
            }
        }
    }

    private void Rebuild()
    {
        _actors.Clear();
        if (_design is not null)
        {
            RemoveChild(_design);
            _design.QueueFree();
        }

        var host = new Control();
        _design = host;
        AddChild(host);
        var design = UiLayout.Design(host);
        UiLayout.Place(design, new ColorRect { Color = new("0d141b"), MouseFilter = MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
        Text(design, "ROLL FOR HONOR  /  " + T("VISUAL STUDIES", "ВІЗУАЛЬНІ ПРОБИ"), 20, new Rect2(44, 20, 1200, 38), HonorTheme.Brass);
        var title = Gallery switch
        {
            0 => T("Item cards · five rarities, three treatments", "Картки предметів · п’ять рідкостей, три стилі"),
            1 => T("Equipment · inventory and world silhouettes", "Спорядження · вигляд в інвентарі та світі"),
            _ => T("Character · silhouette and motion", "Персонаж · силует і рух")
        };
        Text(design, title, 32, new Rect2(44, 62, 1580, 50));
        Text(design, T("Presentation prototypes · sample stats · no gameplay changes", "Демонстраційні зразки · умовні характеристики · ігрові правила не змінено"), 18, new Rect2(44, 112, 1660, 35), HonorTheme.Muted);

        if (Gallery == 0)
        {
            Cards(design);
        }
        else if (Gallery == 1)
        {
            Equipment(design);
        }
        else
        {
            Characters(design);
        }

        Navigation(design);
    }

    private void Cards(Control design)
    {
        string[] styles = [T("01 / FIELD NOTES", "01 / ПОХІДНІ ЗАПИСИ"), T("02 / ARMORY", "02 / ЗБРОЯРНЯ"), T("03 / RELIQUARY", "03 / РЕЛІКВАРІЙ")];
        string[] names = [T("Oathkeeper", "Вартовий присяги"), T("Ashwood bow", "Ясеновий лук"), T("Sentinel cuirass", "Кіраса вартового"), T("Storm wand", "Паличка буревію"), T("Crown of the last watch", "Вінець останньої варти")];
        string[] rarities = [T("COMMON", "ЗВИЧАЙНИЙ"), T("UNCOMMON", "НЕЗВИЧАЙНИЙ"), T("RARE", "РІДКІСНИЙ"), T("EPIC", "ЕПІЧНИЙ"), T("LEGENDARY", "ЛЕГЕНДАРНИЙ")];
        for (var style = 0; style < 3; style++)
        {
            var y = 162 + style * 268;
            Text(design, styles[style], 15, new Rect2(44, y, 1800, 26), HonorTheme.Brass);
            for (var rarity = 0; rarity < 5; rarity++)
            {
                var color = RarityColors[rarity];
                var card = UiLayout.Panel(design, $"Card{style}_{rarity}", new Rect2(44 + rarity * 370, y + 31, 352, 226));
                var background = style == 0 ? new Color("d7ccac") : style == 1 ? new Color("18232c") : new Color("211d2a");
                var foreground = style == 0 ? new Color("242f33") : new Color("e3e4de");
                var box = HonorTheme.Panel(background, style == 0 ? new("8c7957") : color.Darkened(0.25f), 0);
                box.SetBorderWidthAll(style == 2 ? 2 : 1);
                card.AddThemeStyleboxOverride("panel", box);
                UiLayout.Place(card, new ColorRect { Color = color }, new Rect2(1, 1, 350, style == 2 ? 5 : 2));
                if (style == 2)
                {
                    Ornament(card, color);
                }

                var rarityText = style == 0 ? color.Darkened(0.48f) : color;
                Text(card, rarities[rarity] + "  /  " + T("ILVL 30", "РІВ. ПР. 30"), 12, new Rect2(15, 8, 322, 22), rarityText);
                Text(card, names[rarity], 20, new Rect2(15, 34, 322, 48), foreground);
                AddViewport(card, new Rect2(12, 88, 92, 118), StudyModels.Equipment(Kinds[rarity], color), 2.8f, Vector3.Zero, -1, false);
                var stat = rarity == 2 ? T("ARMOR", "БРОНЯ") : rarity == 4 ? T("EVASION", "УХИЛЕННЯ") : T("DAMAGE", "ШКОДА");
                Text(card, stat, 11, new Rect2(116, 90, 220, 18), rarityText);
                Text(card, rarity == 2 ? "124" : rarity == 4 ? "86" : "12–24", 30, new Rect2(116, 111, 220, 38), foreground);
                var bonus = rarity == 0 ? T("No affixes", "Без афіксів") : rarity == 2 ? T("+18 maximum health", "+18 до максимуму здоров’я") : T("+12% attack speed", "+12% до швидкості атаки");
                Text(card, bonus, 14, new Rect2(116, 154, 220, 35), foreground);
                var footer = style == 2 ? T("“The watch endures.”", "«Варта триває».") : T("Level 3 · Strength 8", "Рівень 3 · Сила 8");
                Text(card, footer, 12, new Rect2(116, 193, 220, 22), rarityText);
            }
        }
    }

    private void Equipment(Control design)
    {
        string[] kinds = ["sword", "bow", "armor", "wand", "helmet", "shield", "boots", "ring"];
        string[] names = [T("Sword", "Меч"), T("Bow", "Лук"), T("Cuirass", "Кіраса"), T("Wand", "Паличка"), T("Helmet", "Шолом"), T("Shield", "Щит"), T("Boots", "Чоботи"), T("Ring", "Перстень")];
        Text(design, T("INVENTORY / shared 3D silhouette", "ІНВЕНТАР / спільний тривимірний силует"), 18, new Rect2(44, 166, 1800, 30), HonorTheme.Brass);
        for (var i = 0; i < kinds.Length; i++)
        {
            var x = 44 + i * 232;
            var cell = UiLayout.Panel(design, "Inventory" + i, new Rect2(x, 210, 214, 260));
            AddViewport(cell, new Rect2(8, 8, 198, 200), StudyModels.Equipment(kinds[i], RarityColors[i % 5]), 2.9f, Vector3.Zero, -1);
            Text(cell, names[i], 18, new Rect2(8, 214, 198, 34));
        }

        Text(design, T("WORLD / same models, fixed scale and neutral lighting", "СВІТ / ті самі моделі, спільний масштаб і нейтральне освітлення"), 18, new Rect2(44, 492, 1800, 35), HonorTheme.Brass);
        var display = new Node3D();
        for (var i = 0; i < kinds.Length; i++)
        {
            var model = StudyModels.Equipment(kinds[i], RarityColors[i % 5]);
            display.AddChild(model);
            model.Position = new((i - 3.5f) * 2.5f, 1.1f, 0);
            model.RotationDegrees = new(0, -18, 0);
            var pedestal = new MeshInstance3D
            {
                Position = new(model.Position.X, -0.16f, 0),
                Mesh = new CylinderMesh { TopRadius = 0.85f, BottomRadius = 0.95f, Height = 0.22f, RadialSegments = 6 },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new("303d48"), Roughness = 0.95f }
            };
            display.AddChild(pedestal);
        }

        AddViewport(design, new Rect2(44, 542, 1838, 380), display, 6.3f, new(0, 0.6f, 0), -1, false);
        Text(design, T("Original mesh studies. No downloaded assets or texture dependencies. World pickups still need integration.", "Оригінальні пробні моделі без завантажених ресурсів і текстур. Підключення до предметів у грі — окремий етап."), 18, new Rect2(44, 936, 1838, 40), HonorTheme.Muted);
    }

    private static void Ornament(Control card, Color color)
    {
        foreach (var corner in new[] { new Vector2(6, 6), new Vector2(346, 6), new Vector2(6, 220), new Vector2(346, 220) })
        {
            var direction = new Vector2(corner.X < 100 ? 1 : -1, corner.Y < 100 ? 1 : -1);
            card.AddChild(new Line2D
            {
                Points = [corner + new Vector2(direction.X * 18, 0), corner, corner + new Vector2(0, direction.Y * 18)],
                Width = 2,
                DefaultColor = color
            });
        }

        card.AddChild(new Line2D { Points = [new(116, 188), new(325, 188)], Width = 1, DefaultColor = color.Darkened(0.45f) });
    }

    private void Characters(Control design)
    {
        string[] titles = [T("00 / Capsule", "00 / Капсула"), T("01 / Armored wanderer", "01 / Мандрівний воїн"), T("02 / Living d6", "02 / Живий кубик d6"), T("03 / Runebound d20", "03 / Рунний d20")];
        string[] descriptions = [T("Current silhouette baseline.", "Поточний силует для порівняння."), T("Jointed limbs, armor and sword. Procedural motion; no skeletal rig yet.", "Суглоби, обладунок і меч. Програмний рух; скелетної анімації ще немає."), T("Readable faces, levitation and roll. Strong silhouette at distance.", "Чіткі грані, ширяння та перекочування. Виразний силует здалеку."), T("Twenty numbered faces. A direct link to the combat dice.", "Двадцять нумерованих граней. Прямий зв’язок із бойовими кубиками.")];
        for (var kind = 0; kind < 4; kind++)
        {
            var panel = UiLayout.Panel(design, "Character" + kind, new Rect2(44 + kind * 464, 174, 446, 716));
            Text(panel, titles[kind], 24, new Rect2(22, 16, 402, 70), HonorTheme.Brass);
            AddViewport(panel, new Rect2(12, 100, 422, 450), StudyModels.Character(kind), 3.8f, new(0, 0.95f, 0), kind);
            Text(panel, descriptions[kind], 19, new Rect2(22, 572, 402, 120));
        }

        string[] motions = [T("Idle", "Спокій"), T("Walk / roll", "Хода / перекочування"), T("Attack", "Атака")];
        for (var i = 0; i < motions.Length; i++)
        {
            var selected = i;
            UiLayout.Place(design, UiLayout.Button(motions[i], () => _motion = selected), new Rect2(44 + i * 420, 918, 400, 54));
        }

        UiLayout.Place(design, UiLayout.Button(T("Turntable on/off", "Увімкнути / зупинити огляд"), () => _turn = !_turn), new Rect2(1304, 918, 582, 54));
    }

    private void AddViewport(Control parent, Rect2 bounds, Node3D model, float cameraSize, Vector3 target, int kind, bool animate = true)
    {
        var container = UiLayout.Place(parent, new SubViewportContainer { Stretch = true, MouseFilter = MouseFilterEnum.Ignore }, bounds);
        var viewport = new SubViewport
        {
            Size = new((int)bounds.Size.X, (int)bounds.Size.Y),
            OwnWorld3D = true,
            TransparentBg = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            Msaa3D = Viewport.Msaa.Msaa4X
        };
        container.AddChild(viewport);
        viewport.AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color,
                BackgroundColor = new("121d27"),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new("acbfd5"),
                AmbientLightEnergy = 0.65f,
                TonemapMode = global::Godot.Environment.ToneMapper.Filmic
            }
        });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new(-45, -35, 0), LightColor = new("ffe3b1"), LightEnergy = 1.8f });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new(-25, 140, 0), LightColor = new("91bfd9"), LightEnergy = 0.8f });
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = cameraSize, Position = target + new Vector3(0, 1.5f, 5), Current = true };
        viewport.AddChild(camera);
        camera.LookAt(target);
        viewport.AddChild(model);
        model.RotationDegrees = new(0, 18, 0);
        if (animate)
        {
            _actors.Add((model, kind));
        }
    }

    private void Navigation(Control design)
    {
        string[] labels = [T("Item cards", "Картки предметів"), T("Equipment", "Спорядження"), T("Characters", "Персонажі")];
        for (var i = 0; i < 3; i++)
        {
            var page = i;
            UiLayout.Place(design, UiLayout.Button(labels[i], () =>
            {
                Gallery = page;
                Rebuild();
            }, Gallery == i), new Rect2(44 + i * 390, 1008, 370, 48));
        }

        UiLayout.Place(design, UiLayout.Button(_uk ? "English" : "Українська", () =>
        {
            _uk = !_uk;
            Rebuild();
        }), new Rect2(1450, 1008, 200, 48));
        UiLayout.Place(design, UiLayout.Button(T("Main menu", "Головне меню"), () => GetTree().ChangeSceneToFile("res://Bootstrap.tscn")), new Rect2(1668, 1008, 214, 48));
    }

    private string T(string english, string ukrainian) => _uk ? ukrainian : english;

    private static void Text(Control parent, string value, int size, Rect2 bounds, Color? color = null)
    {
        var label = new Label
        {
            Text = value,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? HonorTheme.Parchment);
        UiLayout.Place(parent, label, bounds);
    }
}
