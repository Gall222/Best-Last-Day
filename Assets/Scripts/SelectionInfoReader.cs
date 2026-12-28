using System.Text;
using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

// Short-lived read context for a single refresh. No component references survive it.
internal readonly struct SelectionInfoReader
{
    private readonly EntityManager em;
    private readonly double now;

    public SelectionInfoReader(World world)
    {
        em = world.EntityManager;
        now = world.Time.ElapsedTime;
    }

    public bool Read<T>(Entity e, out T value) where T : unmanaged, IComponentData
    {
        value = default;
        if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<T>(e)) return false;
        value = em.GetComponentData<T>(e);
        return true;
    }

    private bool Monster(Entity e) => em.HasComponent<ZombieTag>(e) || em.HasComponent<InfectedHealth>(e);
    public bool Belongs(Entity e, Entity building) =>
        Read(e, out InsideBuilding inside) && inside.Building == building && Read(building, out Building _);

    private string Name(Entity e)
    {
        if (e == Entity.Null || !em.Exists(e)) return "—";
        if (Read(e, out Building b)) return b.Name.Length > 0 ? b.Name.ToString() : $"Здание {e.Index}:{e.Version}";
        if (Read(e, out BuildingEntrance door))
            return (Read(door.Building, out Building _) ? Name(door.Building) : "—") + $" · вход {e.Index}";
        string id = Read(e, out CitizenIdentity identity) ? $"#{identity.Id}" : $"{e.Index}:{e.Version}";
        return (Monster(e) ? "Зомби " : "Житель ") + id;
    }

    internal bool Health(Entity e, out float current, out float max)
    {
        current = max = 0;
        if (Monster(e))
        {
            if (!Read(e, out InfectedHealth z)) return false;
            current = z.Current;
            max = z.Max;
        }
        else
        {
            if (!Read(e, out CitizenHealth c)) return false;
            current = c.Current;
            max = c.Max;
        }
        return true;
    }

    private bool Dead(Entity e) => (Read(e, out CitizenStateComponent s) && s.Value == CitizenState.Dead) ||
        (Health(e, out float hp, out _) && hp <= 0);

    internal enum IndoorActivity { None, Searching, Fighting }

    internal IndoorActivity Activity(Entity e, InsideBuilding inside)
    {
        Entity target = inside.IndoorTarget;
        if (!Belongs(target, inside.Building) || Monster(e) == Monster(target) || Dead(e) || Dead(target))
            return IndoorActivity.None;
        return inside.SearchUntil > now ? IndoorActivity.Searching : IndoorActivity.Fighting;
    }

    private static string Point(float3 p) => $"X {p.x:0.0}   Z {p.z:0.0}";

    public struct Info
    {
        public string Title, Summary, Details, Section, Location, HealthText;
        public float Fraction;
        public Entity Building;
    }

    public Info Character(Entity e)
    {
        var data = new Info { Title = Name(e), HealthText = "Здоровье   —" };
        if (Health(e, out float hp, out float max))
        {
            data.HealthText = $"Здоровье   {hp:0.#} / {max:0.#}";
            if (max > 0) data.Fraction = math.saturate(hp / max);
        }
        bool zombie = Monster(e);
        bool dead = Dead(e);
        bool indoors = Read(e, out InsideBuilding inside);
        string location = Read(e, out LocalTransform transform) ? Point(transform.Position) : "—";
        if (indoors)
        {
            location = Name(inside.Building);
            if (Read(inside.Building, out Building _)) data.Building = inside.Building;
        }
        data.Location = indoors ? $"В здании · {location}" : $"Улица · {location}";
        string action = "—", target = "—";
        bool hasState = Read(e, out CitizenStateComponent state);
        bool hasBody = Read(e, out KnockdownTarget body);
        var summary = new StringBuilder();
        if (zombie)
        {
            data.Section = "Параметры зомби";
            bool moving = Read(e, out InfectedMovement movement);
            bool armed = Read(e, out ZombieAttack attack);
            string speed = moving ? $"{movement.Speed:0.##} м/с" : "—";
            data.Details = $"Скорость погони   {speed}\n" + (armed
                ? $"Урон   {attack.Damage:0.#}\nДальность   {attack.AttackRange:0.##} м"
                : "Урон   —\nДальность   —");
            if (armed && attack.State != ZombieAttackState.None)
            {
                action = attack.State == ZombieAttackState.Starting ? "Замах" : "Атака";
                target = Name(attack.HitTarget);
            }
            else if (Read(e, out InfectedTarget z))
            {
                if (z.PursuitSuspended != 0) action = "Погоня приостановлена";
                else if (z.Target != Entity.Null) { action = "Преследование"; target = Name(z.Target); }
                else if (z.HasMemory && z.KnownEntrance != Entity.Null) { action = "К двери"; target = Name(z.KnownEntrance); }
                else if (z.HasMemory || z.SearchRemaining > 0)
                {
                    action = z.SearchRemaining > 0 ? "Поиск" : "К последней позиции";
                    target = Point(z.LastKnownPosition);
                }
                else if (moving)
                {
                    action = movement.Wander.Paused ? "Пауза" : movement.Wander.To != Entity.Null ? "Блуждание" : "Ожидание";
                    if (!movement.Wander.Paused && Read(movement.Wander.To, out PanicPoint node))
                    {
                        target = Point(node.Position);
                        using var settings = em.CreateEntityQuery(ComponentType.ReadOnly<ZombieVirusConfig>());
                        if (settings.TryGetSingleton(out ZombieVirusConfig virus))
                        {
                            float pace = virus.Wandering.Speed > 0 ? virus.Wandering.Speed : ZombieWanderSettings.DefaultSpeed;
                            data.Details += $"\nСкорость блуждания   {pace:0.##} м/с";
                        }
                    }
                }
            }
        }
        else
        {
            data.Section = "Личность";
            data.Details = Read(e, out AgentPersonality p)
                ? $"Агрессия   {p.Aggression:0.00}\nСмелость   {p.Courage:0.00}\nСтрах   {p.Fear:0.00}\nЛюбопытство   {p.Curiosity:0.00}\nСопротивление панике   {p.PanicResistance:0.00}\nНеуклюжесть   {p.Clumsiness:0.00}" : "—";
            string mode = Read(e, out CitizenLifeMode life) ? life.Value.ToString() : "—";
            bool hasPlan = Read(e, out CitizenIntent plan);
            string intent = hasPlan ? plan.Type.ToString() + (plan.Suspended != 0 ? " (пауза)" : "") : "—";
            summary.AppendLine($"Режим   {mode}\nНамерение   {intent}");
            if (hasState)
            {
                action = state.Value switch
                {
                    CitizenState.Walking => "Прогулка",
                    CitizenState.Idle => "Ожидание",
                    CitizenState.Observing => "Наблюдение",
                    CitizenState.Panic => "Бегство",
                    CitizenState.Terrified => "В страхе",
                    _ => state.Value.ToString()
                };
                if (state.Value == CitizenState.Idle && hasPlan && plan.Type == CitizenIntentType.SeekShelter && plan.Suspended == 0)
                {
                    target = Name(plan.TargetEntrance);
                    action = !Read(plan.TargetEntrance, out BuildingEntrance entrance) ? "Поиск укрытия" :
                        Read(e, out LocalTransform t) && entrance.Contains(t.Position) ? "У входа" :
                        Read(e, out LocalObstacleAvoidance local) && local.ShelterMoving != 0 ? "Бежит к укрытию" : "Подход к укрытию";
                }
                else if (state.Value == CitizenState.Fighting && Read(e, out CitizenMelee melee))
                {
                    action = melee.Moving != 0 ? "Сближение" : $"Бой · {melee.Phase}";
                    target = Name(melee.Target);
                }
                else if (state.Value == CitizenState.Observing && Read(e, out AgentDecision decision)) target = Name(decision.Target);
                else if (Read(e, out CitizenNavigation nav) && (state.Value == CitizenState.Walking ||
                    (state.Value == CitizenState.Panic && nav.PanicTargetSet != 0))) target = Point(nav.TargetPosition);
            }
            if (Read(e, out CitizenDeathProgress death))
            {
                if (death.Amount < 1) summary.AppendLine($"Превращение   {math.saturate(death.Amount) * 100:0.#}%");
                else
                {
                    using var config = em.CreateEntityQuery(ComponentType.ReadOnly<ZombieVirusConfig>());
                    summary.AppendLine(config.TryGetSingleton(out ZombieVirusConfig virus)
                        ? $"До подъёма   {math.max(0, virus.ReviveDelay - death.ReviveElapsedTime):0.0} с" : "Ожидание подъёма");
                }
            }
        }
        if (indoors)
        {
            var activity = Activity(e, inside);
            action = activity == IndoorActivity.Fighting ? "Внутренний бой" :
                activity == IndoorActivity.Searching ? "Поиск внутри" : "В здании";
            target = activity == IndoorActivity.None ? "—" : Name(inside.IndoorTarget);
        }
        if (dead) { action = "Погиб"; target = "—"; }
        else if (!indoors && hasBody && body.State != BodyState.Standing) action = body.State.ToString();
        string behavior = hasState ? state.Value.ToString() : "—";
        string physical = hasBody ? body.State.ToString() : "—";
        data.Summary = $"Действие   {action}\nЦель   {target}\nСостояние   {behavior}\nФизически   {physical}\n" + summary.ToString().TrimEnd();
        return data;
    }

    public string ResidentLabel(Entity person)
    {
        string status = Dead(person) ? "погиб" : Health(person, out float hp, out _) ? $"{hp:0.#} HP" : "—";
        return $"{Name(person)}   ·   {status}";
    }

    public string GroupLabel(Entity person)
    {
        if (!Read(person, out InfectedHealth hp)) return "—";
        return $"{Name(person)}   ·   {hp.Current:0.#} / {hp.Max:0.#} HP";
    }

    public Info House(Entity e, Building building, BuildingPopulationSnapshot.Entry entry)
    {
        var count = entry.Count;
        string combat = entry.Fighting ? "Идёт бой" :
            count.Humans > 0 && count.Monsters > 0 ? "Противники внутри" : "Нет";
        var doors = new StringBuilder();
        using var query = em.CreateEntityQuery(ComponentType.ReadOnly<BuildingEntrance>());
        using var entrances = query.ToEntityArray(Allocator.Temp);
        foreach (var entrance in entrances)
        {
            var area = em.GetComponentData<BuildingEntrance>(entrance);
            if (area.Building != e) continue;
            string status = Read(entrance, out Door d) ? $"{d.State}   {d.Health:0.#} HP" : "—";
            doors.AppendLine($"Вход {entrance.Index}   {status}" + (area.Available == 0 ? " · недоступен" : ""));
        }
        return new Info {
            Title = Name(e), Section = "Двери", Details = doors.Length == 0 ? "—" : doors.ToString().TrimEnd(),
            Summary = $"Тип   {building.Type}\nВместимость   {count.Humans} / {building.Capacity}\nЛюди   {count.Humans}\nМонстры   {count.Monsters}\nПогибшие   {count.Dead}\nВнутренний бой   {combat}"
        };
    }
}
