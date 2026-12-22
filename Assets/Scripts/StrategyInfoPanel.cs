using System.Collections.Generic;
using Components;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

[DefaultExecutionOrder(150)] // Project counters after camera motion and world selection.
[RequireComponent(typeof(UIDocument))]
[DisallowMultipleComponent]
public sealed class StrategyInfoPanel : MonoBehaviour
{
    [SerializeField] private StrategySelectionController selection;
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.2f;

    private static StrategyInfoPanel active;
    private int blockedFrame = -1;
    private double nextRefresh;
    private World world;
    private Entity current;
    private VisualElement sidebar;
    private ScrollView content;
    private Label title, summary, section, details, location;
    private ProgressBar health;
    private Button close, back;
    private Foldout occupants;
    private ListView people;
    private readonly List<(Entity entity, string label)> rows = new();
    private readonly BuildingPopulationSnapshot population = new();
    private BuildingCountersView counters;
    private bool countersDirty;

    internal static bool BlocksSelection() => BlocksPointer() ||
        (active && Mouse.current != null && active.counters.BlocksSelection(Mouse.current.position.ReadValue()));

    internal static bool BlocksPointer()
    {
        if (!active || Mouse.current == null) return false;
        return active.Blocks(Mouse.current.position.ReadValue());
    }

    private bool Blocks(Vector2 pixel)
    {
        if (blockedFrame == Time.frameCount) return true;
        if (current == Entity.Null || sidebar?.panel == null || !sidebar.visible ||
            sidebar.resolvedStyle.display == DisplayStyle.None) return false;
        pixel.y = Screen.height - pixel.y;
        return sidebar.worldBound.Contains(RuntimePanelUtils.ScreenToPanel(sidebar.panel, pixel));
    }

    private void OnEnable()
    {
        if (!selection) selection = FindAnyObjectByType<StrategySelectionController>();
        var root = GetComponent<UIDocument>().rootVisualElement;
        sidebar = root?.Q("sidebar");
        var layer = root?.Q("building-counters");
        if (!selection || sidebar == null || layer == null)
        {
            Debug.LogError("Назначьте StrategyInfoPanel.uxml и StrategySelectionController.", this);
            enabled = false;
            return;
        }
        root.pickingMode = PickingMode.Ignore;
        counters = new BuildingCountersView(layer, selection);
        content = sidebar.Q<ScrollView>("content");
        title = sidebar.Q<Label>("title");
        summary = sidebar.Q<Label>("summary");
        section = sidebar.Q<Label>("section");
        details = sidebar.Q<Label>("details");
        location = sidebar.Q<Label>("location");
        health = sidebar.Q<ProgressBar>("health");
        close = sidebar.Q<Button>("close");
        back = sidebar.Q<Button>("back");
        occupants = sidebar.Q<Foldout>("occupants");
        people = sidebar.Q<ListView>("people");
        people.makeItem = MakeRow;
        people.bindItem = BindRow;
        people.itemsSource = rows;
        occupants.RegisterValueChangedCallback(Expand);
        close.clicked += Close;
        back.clicked += ReturnToBuilding;
        selection.SelectionChanged += Changed;
        active = this;
        Changed(selection.SelectedEntity);
    }

    private void OnDisable()
    {
        if (active != this) return;
        active = null;
        counters.Dispose();
        counters = null;
        population.Refresh(null, Entity.Null, rows);
        if (selection) selection.SelectionChanged -= Changed;
        occupants.UnregisterValueChangedCallback(Expand);
        close.clicked -= Close;
        back.clicked -= ReturnToBuilding;
        people.itemsSource = null;
        Hide();
    }

    private void Close()
    {
        blockedFrame = Time.frameCount;
        if (selection) selection.ClearSelection();
    }

    private void Hide()
    {
        current = Entity.Null;
        world = null;
        rows.Clear();
        sidebar.style.display = DisplayStyle.None;
    }

    private void Changed(Entity entity)
    {
        current = entity;
        world = selection.SelectedWorld;
        occupants.SetValueWithoutNotify(false);
        content.scrollOffset = Vector2.zero;
        people.Q<ScrollView>().scrollOffset = Vector2.zero;
        Refresh();
    }

    private void Expand(ChangeEvent<bool> evt) => Refresh();

    private bool Valid() => selection && world != null && world.IsCreated &&
        world == World.DefaultGameObjectInjectionWorld && world == selection.SelectedWorld &&
        current != Entity.Null && current == selection.SelectedEntity && world.EntityManager.Exists(current);

    private void Update()
    {
        if (population.Source != World.DefaultGameObjectInjectionWorld ||
            Time.unscaledTimeAsDouble >= nextRefresh) Refresh();
    }

    private void LateUpdate()
    {
        if (countersDirty)
        {
            counters.Refresh(population);
            countersDirty = false;
        }
        counters.Position();
    }

    private void Refresh()
    {
        bool valid = Valid();
        population.Refresh(World.DefaultGameObjectInjectionWorld,
            valid && occupants.value ? current : Entity.Null, rows);
        countersDirty = true;
        nextRefresh = Time.unscaledTimeAsDouble + refreshInterval;
        if (!valid) { Hide(); return; }
        var reader = new SelectionInfoReader(world);
        bool house = reader.Read(current, out Building building);
        population.Buildings.TryGetValue(current, out var stats);
        var data = house ? reader.House(current, building, stats) : reader.Character(current);
        sidebar.style.display = DisplayStyle.Flex;
        title.text = data.Title;
        summary.text = data.Summary;
        section.text = data.Section;
        details.text = data.Details;
        health.style.display = location.style.display = house ? DisplayStyle.None : DisplayStyle.Flex;
        health.title = data.HealthText ?? "";
        health.value = data.Fraction;
        location.text = data.Location ?? "";
        back.style.display = data.Building == Entity.Null ? DisplayStyle.None : DisplayStyle.Flex;
        occupants.style.display = house ? DisplayStyle.Flex : DisplayStyle.None;
        if (house && occupants.value)
        {
            occupants.text = $"Обитатели ({rows.Count})";
            people.RefreshItems();
        }
        else occupants.text = "Обитатели";
    }

    private VisualElement MakeRow()
    {
        var button = new Button();
        button.clicked += () =>
        {
            if (button.userData is Entity e) SelectOccupant(e);
        };
        return button;
    }

    private void BindRow(VisualElement element, int index)
    {
        var row = rows[index];
        element.userData = row.entity;
        ((Button)element).text = row.label;
    }

    private void SelectOccupant(Entity e)
    {
        if (Valid() && new SelectionInfoReader(world).Belongs(e, current)) selection.TrySelect(world, e);
    }

    private void ReturnToBuilding()
    {
        if (!Valid()) return;
        var reader = new SelectionInfoReader(world);
        if (reader.Read(current, out InsideBuilding inside) && reader.Read(inside.Building, out Building _))
            selection.TrySelect(world, inside.Building);
    }
}
