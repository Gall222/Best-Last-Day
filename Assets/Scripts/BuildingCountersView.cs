using System.Collections.Generic;
using Components;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

// One pooled screen-space layer in the strategy document.
internal sealed class BuildingCountersView
{
    private const int Height = 26, RoofGap = 8, Spacing = 4;
    private const int DigitWidth = 11, CategoryPadding = 26;

    private sealed class Counter : VisualElement
    {
        private readonly Label humans, monsters, dead;
        internal Entity Building;
        internal Vector3 Roof;
        internal Rect Bounds;
        internal float Distance;
        internal int Width;
        internal bool Selected, Fighting;

        internal Counter()
        {
            AddToClassList("building-counter");
            style.height = Height;
            humans = AddCategory("human-count");
            monsters = AddCategory("monster-count");
            dead = AddCategory("dead-count");
            style.display = DisplayStyle.None;
        }

        private Label AddCategory(string className)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            label.Add(new VisualElement { pickingMode = PickingMode.Ignore });
            Add(label);
            return label;
        }

        private static int SetLabel(Label label, int count)
        {
            label.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (count == 0) return 0;
            string text = count.ToString();
            label.text = text;
            label.style.width = DigitWidth * (text.Length + 1);
            return CategoryPadding + DigitWidth * text.Length;
        }

        internal void Bind(Entity building, Vector3 roof, BuildingPopulationSnapshot.Entry entry)
        {
            Building = building;
            Roof = roof;
            Fighting = entry.Fighting;
            EnableInClassList("combat", Fighting);
            Width = SetLabel(humans, entry.Count.Humans) + SetLabel(monsters, entry.Count.Monsters)
                + SetLabel(dead, entry.Count.Dead);
            style.width = Width;
        }
    }

    private readonly VisualElement layer;
    private readonly StrategySelectionController selection;
    private readonly Camera camera;
    private readonly List<Counter> pool = new(), candidates = new();
    private readonly List<Rect> occupied = new();
    private World world;
    private int used;
    private int pressedFrame = -1;

    internal BuildingCountersView(VisualElement layer, StrategySelectionController selection)
    {
        this.layer = layer;
        this.selection = selection;
        camera = selection.GetComponent<Camera>();
        layer.RegisterCallback<PointerDownEvent>(OnPress, TrickleDown.TrickleDown);
    }

    internal void Dispose()
    {
        layer.UnregisterCallback<PointerDownEvent>(OnPress, TrickleDown.TrickleDown);
        layer.Clear();
    }

    private void OnPress(PointerDownEvent evt)
    {
        if (evt.button != 0 || !(evt.target is Counter counter)) return;
        pressedFrame = Time.frameCount;
        evt.StopPropagation();
        if (selection && selection.isActiveAndEnabled && Valid(counter))
            selection.TrySelect(world, counter.Building);
    }

    internal bool BlocksSelection(Vector2 pixel)
    {
        if (pressedFrame == Time.frameCount) return true;
        if (layer.panel == null || used == 0) return false;
        pixel.y = Screen.height - pixel.y;
        return layer.panel.Pick(RuntimePanelUtils.ScreenToPanel(layer.panel, pixel)) is Counter;
    }

    private bool Valid(Counter counter) => world != null && world.IsCreated &&
        world == World.DefaultGameObjectInjectionWorld && world.EntityManager.HasComponent<Building>(counter.Building);

    internal void Refresh(BuildingPopulationSnapshot snapshot)
    {
        world = snapshot.Source;
        int previous = used;
        used = 0;
        if (selection && world != null && world.IsCreated && snapshot.Buildings.Count > 0 &&
            selection.TryPhysics(world, out var physics))
        {
            foreach (var pair in snapshot.Buildings)
            {
                var count = pair.Value.Count;
                if (count.Humans == 0 && count.Monsters == 0 && count.Dead == 0) continue;
                int index = physics.GetRigidBodyIndex(pair.Key);
                if (index < 0) continue;
                var body = physics.CollisionWorld.Bodies[index];
                if (!body.Collider.IsCreated) continue;
                var bounds = body.CalculateAabb();
                var roof = bounds.Center;
                roof.y = bounds.Max.y;
                if (used == pool.Count)
                {
                    var counter = new Counter();
                    layer.Add(counter);
                    pool.Add(counter);
                }
                pool[used++].Bind(pair.Key, roof, pair.Value);
            }
        }
        for (int i = used; i < previous; i++) pool[i].style.display = DisplayStyle.None;
    }

    private static int Priority(Counter a, Counter b)
    {
        int order = b.Selected.CompareTo(a.Selected);
        if (order == 0) order = b.Fighting.CompareTo(a.Fighting);
        if (order == 0) order = a.Distance.CompareTo(b.Distance);
        return order != 0 ? order : a.Building.Index.CompareTo(b.Building.Index);
    }

    internal void Position()
    {
        if (used == 0 || layer.panel == null) return;
        candidates.Clear();
        occupied.Clear();
        for (int i = 0; i < used; i++)
        {
            var item = pool[i];
            if (!camera || !camera.isActiveAndEnabled || !selection || !Valid(item) || !Project(item))
            {
                item.style.display = DisplayStyle.None;
                continue;
            }
            item.Selected = item.Building == selection.SelectedEntity;
            item.Distance = (camera.transform.position - item.Roof).sqrMagnitude;
            candidates.Add(item);
        }
        candidates.Sort(Priority);
        foreach (var item in candidates)
        {
            var rect = item.Bounds;
            bool visible = true;
            foreach (var other in occupied)
                if (rect.Overlaps(other)) { visible = false; break; }
            item.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) continue;
            item.style.translate = new Translate(rect.x, rect.y);
            occupied.Add(new Rect(rect.x - Spacing, rect.y - Spacing,
                rect.width + 2 * Spacing, rect.height + 2 * Spacing));
        }
    }

    private bool Project(Counter item)
    {
        Vector3 pixel = camera.WorldToScreenPoint(item.Roof);
        if (pixel.z < camera.nearClipPlane || pixel.z > camera.farClipPlane ||
            !camera.pixelRect.Contains(pixel)) return false;
        var point = layer.WorldToLocal(RuntimePanelUtils.ScreenToPanel(layer.panel,
            new Vector2(pixel.x, Screen.height - pixel.y)));
        var rect = new Rect(point.x - item.Width * 0.5f, point.y - Height - RoofGap, item.Width, Height);
        item.Bounds = rect;
        return rect.xMin >= 0 && rect.yMin >= 0 && rect.xMax <= layer.layout.width && rect.yMax <= layer.layout.height;
    }
}
