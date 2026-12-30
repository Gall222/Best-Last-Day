using System.Collections.Generic;
using Components;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Systems;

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
    private VisualElement strategyLayer, reticle;
    private Label interactionHint;
    private VisualElement sidebar;
    private ScrollView content;
    private Label title, summary, section, details, location;
    private ProgressBar health;
    private Button close, back;
    private Label owner;
    private Button control;
    private CharacterControlSystem.Action displayedAction;
    private int displayedPlayer;
    private Foldout occupants;
    private ListView people;
    private VisualElement box;
    private ListView group;
    private Button groupBack;
    private Entity inspected;
    private readonly List<(Entity entity, string label)> rows = new();
    private readonly BuildingPopulationSnapshot population = new();
    private BuildingCountersView counters;
    private bool countersDirty;

    internal static void ShowBox(Rect? pixels)
    {
        if (!active || active.box?.panel == null) return;
        var frame = active.box;
        if (!pixels.HasValue) { frame.style.display = DisplayStyle.None; return; }
        Rect r = pixels.Value;
        Vector2 Convert(float x, float y) => frame.parent.WorldToLocal(
            RuntimePanelUtils.ScreenToPanel(frame.panel, new Vector2(x, Screen.height - y)));
        var top = Convert(r.xMin, r.yMax);
        var bottom = Convert(r.xMax, r.yMin);
        frame.style.left = top.x;
        frame.style.top = top.y;
        frame.style.width = bottom.x - top.x;
        frame.style.height = bottom.y - top.y;
        frame.style.display = DisplayStyle.Flex;
    }

    internal static bool BlocksSelection() => BlocksPointer() ||
        (active && Mouse.current != null && active.counters.BlocksSelection(Mouse.current.position.ReadValue()));

    internal static bool BlocksManualPointer(Vector2 pixel)
    {
        if (!active || active.reticle?.panel == null) return false;
        var panel = active.reticle.panel;
        pixel.y = Screen.height - pixel.y;
        var hit = panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, pixel));
        return hit != null && hit != panel.visualTree && hit.enabledInHierarchy;
    }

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
        strategyLayer = root?.Q("strategy-layer");
        reticle = root?.Q("aim-reticle");
        interactionHint = root?.Q<Label>("interaction-hint");
        sidebar = root?.Q("sidebar");
        var layer = root?.Q("building-counters");
        if (!selection || sidebar == null || layer == null || strategyLayer == null || reticle == null)
        {
            Debug.LogError("Назначьте StrategyInfoPanel.uxml и StrategySelectionController.", this);
            enabled = false;
            return;
        }
        root.pickingMode = PickingMode.Ignore;
        box = root.Q("selection-box");
        group = sidebar.Q<ListView>("group");
        groupBack = sidebar.Q<Button>("group-back");
        group.makeItem = MakeMember;
        group.bindItem = BindMember;
        group.itemsSource = selection.SelectedEntities;
        groupBack.clicked += ReturnToGroup;
        counters = new BuildingCountersView(layer, selection);
        content = sidebar.Q<ScrollView>("content");
        title = sidebar.Q<Label>("title");
        summary = sidebar.Q<Label>("summary");
        section = sidebar.Q<Label>("section");
        details = sidebar.Q<Label>("details");
        location = sidebar.Q<Label>("location");
        health = sidebar.Q<ProgressBar>("health");
        owner = sidebar.Q<Label>("owner");
        control = sidebar.Q<Button>("control");
        control.clicked += RequestControl;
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
        ShowBox(null);
        reticle.style.display = DisplayStyle.None;
        if (interactionHint != null)
        {
            interactionHint.text = string.Empty;
            interactionHint.style.display = DisplayStyle.None;
        }
        active = null;
        groupBack.clicked -= ReturnToGroup;
        group.itemsSource = null;
        counters.Dispose();
        counters = null;
        population.Refresh(null, Entity.Null, rows);
        if (selection) selection.SelectionChanged -= Changed;
        occupants.UnregisterValueChangedCallback(Expand);
        close.clicked -= Close;
        control.clicked -= RequestControl;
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
        inspected = Entity.Null;
        current = entity;
        world = selection.SelectedWorld;
        occupants.SetValueWithoutNotify(false);
        content.scrollOffset = Vector2.zero;
        group.Q<ScrollView>().scrollOffset = Vector2.zero;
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
        bool hidden = selection && selection.InThirdPerson;
        var hint = hidden ? selection.InteractionHint : null;
        if (interactionHint != null && interactionHint.text != (hint ?? string.Empty))
        {
            interactionHint.text = hint ?? string.Empty;
            interactionHint.style.display = hint == null ? DisplayStyle.None : DisplayStyle.Flex;
        }
        strategyLayer.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
        bool show = hidden && selection.ShowReticle;
        reticle.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (show)
        {
            Vector2 offset = Vector2.zero;
            if (selection.TopDown && Mouse.current != null)
            {
                var pixel = Mouse.current.position.ReadValue();
                pixel.y = Screen.height - pixel.y;
                offset = reticle.parent.WorldToLocal(RuntimePanelUtils.ScreenToPanel(reticle.panel, pixel))
                    - reticle.parent.contentRect.center;
            }
            reticle.style.translate = new Translate(offset.x, offset.y);
        }
        if (hidden) return;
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
        bool multiple = selection.SelectedEntities.Count > 1;
        bool listing = multiple && inspected == Entity.Null;
        sidebar.style.display = DisplayStyle.Flex;
        group.style.display = listing ? DisplayStyle.Flex : DisplayStyle.None;
        groupBack.style.display = multiple && !listing ? DisplayStyle.Flex : DisplayStyle.None;
        content.style.display = listing ? DisplayStyle.None : DisplayStyle.Flex;
        if (listing)
        {
            title.text = $"Заражённые · {selection.SelectedEntities.Count}";
            group.RefreshItems();
            return;
        }
        var reader = new SelectionInfoReader(world);
        Entity subject = multiple ? inspected : current;
        bool house = reader.Read(subject, out Building building);
        population.Buildings.TryGetValue(current, out var stats);
        var data = house ? reader.House(subject, building, stats) : reader.Character(subject);
        UpdateControl(subject, house, reader);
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

    private void UpdateControl(Entity subject, bool house, SelectionInfoReader reader)
    {
        owner.style.display = control.style.display = house ? DisplayStyle.None : DisplayStyle.Flex;
        displayedAction = CharacterControlSystem.Action.Unavailable;
        if (house) return;
        var system = world.GetExistingSystemManaged<CharacterControlSystem>();
        LocalPlayer player = default;
        if (system != null) displayedAction = system.Available(subject, out player);
        displayedPlayer = player.PlayerId;
        string name = !reader.Read(subject, out CharacterControl actual) ? "—" :
            actual.PlayerId == 0 ? "ИИ" : $"Игрок #{actual.PlayerId}";
        owner.text = $"Управление   {name}";
        control.text = displayedAction == CharacterControlSystem.Action.Release ? "Освободить управление" :
            player.Team == Team.Infection ? "Вселиться" : "Взять управление";
        control.SetEnabled(displayedAction != CharacterControlSystem.Action.Unavailable);
    }

    private void RequestControl()
    {
        if (!Valid() || displayedAction == CharacterControlSystem.Action.Unavailable) return;
        Entity subject = selection.SelectedEntities.Count > 1 ? inspected : current;
        if (subject == Entity.Null || !selection.SelectedEntities.Contains(subject)) return;
        world.GetExistingSystemManaged<CharacterControlSystem>()?.Request(displayedPlayer, subject, displayedAction);
        control.SetEnabled(false);
    }

    private VisualElement MakeMember()
    {
        var button = new Button();
        button.clicked += () =>
        {
            if (button.userData is Entity entity) InspectMember(entity);
        };
        return button;
    }

    private void BindMember(VisualElement element, int index)
    {
        var entity = selection.SelectedEntities[index];
        element.userData = entity;
        ((Button)element).text = Valid() ? new SelectionInfoReader(world).GroupLabel(entity) : "—";
    }

    private void InspectMember(Entity entity)
    {
        if (!Valid() || !selection.SelectedEntities.Contains(entity) ||
            !StrategyBoxPicker.LiveAlly(world.EntityManager, entity)) return;
        inspected = entity;
        content.scrollOffset = Vector2.zero;
        Refresh();
    }

    private void ReturnToGroup()
    {
        inspected = Entity.Null;
        Refresh();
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
