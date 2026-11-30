using UnityEngine;

namespace Bloom
{
    [DisallowMultipleComponent]
    public sealed class BloomGame : MonoBehaviour
    {
        internal enum Phase { Title, Route, Playing, Paused, Departing, Lost, Won, Map, Inventory }

        private const float Tick = 1f / 120f;
        private const float TakeoffDuration = 2.1f;
        private const float TransferDuration = 1.05f;
        internal const float ExitRange = 3.25f;
        private const float BoardBuffer = .24f;
        internal const int InventoryModuleCount = 4;
        private static readonly BloomItem[] InventoryItems =
        {
            BloomItem.Reel, BloomItem.Coil, BloomItem.Capacitor, BloomItem.Shotgun,
            BloomItem.Repair, BloomItem.MiniMap, BloomItem.AreaMap, BloomItem.Pouch
        };

        [Header("Project Assets")]
        [SerializeField, Tooltip("Edit the theme asset to change colors and visual prefabs.")]
        private BloomTheme theme;
        [SerializeField, Tooltip("Crosswind's roads, houses, hooks, and placements. Use Bloom > Edit Town Layout for scene handles.")]
        private BloomTownDefinition townDefinition;
        [SerializeField, Tooltip("Movement, combat, fuel, and encounter tuning for the trip.")]
        private BloomGameplaySettings gameplaySettings;

        [Header("Editor Playtest")]
        [SerializeField, Tooltip("Enter Crosswind immediately when pressing Play in the Unity Editor.")]
        private bool startAtTownInEditor;
        [SerializeField, Tooltip("The trip seed used by Start At Town In Editor and the town layout preview.")]
        private int editorRunSeed = 28417;

        private bool ownsTheme;
        private Camera view;
        private BloomPaint paint;
        private BloomAudio sound;
        private BloomInterface ui;
        private Vector2 cameraPosition;
        private Vector2 cameraVelocity;
        private Vector2 departureStart;
        private float accumulator;
        private float shake;
        private float takeoff;
        private float boardInput;
        private float announcementTime;
        private BloomCue announcement;
        private Phase mapReturnState;
        private Phase inventoryReturnState;
        private bool muted;
        private float swingBoost;
        private float weaponBoost;
        private int visitedAreas;
        private readonly System.Random seeds = new System.Random();

        internal BloomTheme Theme { get; private set; }
        internal BloomArena Arena { get; private set; }
        internal BloomPlayer Player { get; private set; }
        internal BloomCombat Combat { get; private set; }
        internal BloomFuel Fuel { get; private set; }
        internal BloomGear Gear { get; private set; }
        internal BloomRoute Route { get; } = new BloomRoute();
        internal Phase State { get; private set; }
        internal int LegIndex { get; private set; }
        internal int RouteSelection { get; private set; }
        internal int InventorySelection { get; private set; }
        internal bool InventoryOnGrid { get; private set; }
        internal Vector2Int InventoryCell { get; private set; }
        internal BloomItem? HeldInventoryItem { get; private set; }
        internal int InventoryRotation { get; private set; }
        internal bool InventoryPlacementValid => HeldInventoryItem is BloomItem item &&
            Gear.CanPlace(item, InventoryCell, InventoryRotation);
        internal RectInt InventoryGridBounds
        {
            get
            {
                RectInt bounds = Gear.BackpackBounds;
                if (HeldInventoryItem != BloomItem.Pouch) return bounds;
                int horizontalRoom = Mathf.Min(Gear.PouchReach, Gear.MaximumBackpackWidth - bounds.width);
                int verticalRoom = Mathf.Min(Gear.PouchReach, Gear.MaximumBackpackHeight - bounds.height);
                return new RectInt(bounds.xMin - horizontalRoom, bounds.yMin - verticalRoom,
                    bounds.width + 2 * horizontalRoom, bounds.height + 2 * verticalRoom);
            }
        }
        internal static int InventoryItemCount => InventoryItems.Length;
        internal static int InventoryPouchIndex => InventoryItems.Length - 1;
        internal static BloomItem InventoryItemAt(int index) => InventoryItems[index];
        internal static int InventoryIndexOf(BloomItem item) => System.Array.IndexOf(InventoryItems, item);
        internal BloomStopKind Stop { get; private set; }
        internal float Elapsed { get; private set; }
        internal bool Muted => muted;
        internal bool HeavyUnlocked { get; private set; }
        internal bool UseHeavy { get; private set; }
        internal bool UnlockedThisRun { get; private set; }
        internal bool NearExit => Vector2.Distance(Player.Position, Arena.Exit) < ExitRange &&
            (!Arena.IsStreetMap || Arena.ClearPath(Player.Position, Arena.Exit));
        internal Camera View => view;
        internal bool HasAnnouncement => announcementTime > 0f;
        internal BloomCue Announcement => announcement;
        internal float AnnouncementOpacity => Mathf.Clamp01(announcementTime * 2.5f);
        internal bool DriveTest { get; set; }
        internal int FuelRequiredFor(BloomStopKind kind) => gameplaySettings != null
            ? gameplaySettings.Fuel.Quota(kind) : BloomRoute.FuelFor(kind);

        private void Awake()
        {
            // The controls and small projectile motion benefit from fast, stable render updates.
            Application.targetFrameRate = 120;
            view = GetComponentInChildren<Camera>();
            if (view == null)
            {
                var cameraObject = new GameObject("Bloom Camera");
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(transform, false);
                view = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
            }
            ownsTheme = theme == null;
            Theme = ownsTheme ? ScriptableObject.CreateInstance<BloomTheme>() : theme;
            view.orthographic = true;
            view.orthographicSize = 8.7f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Theme.Background;
            view.nearClipPlane = .1f;
            view.farClipPlane = 50f;

            paint = new BloomPaint(transform, Theme);
            Arena = new BloomArena(paint, townDefinition);
            Player = new BloomPlayer(paint, gameplaySettings);
            Combat = new BloomCombat(paint, Arena, Player, gameplaySettings);
            Fuel = new BloomFuel(paint, Arena, Player, Combat, gameplaySettings);
            Gear = new BloomGear(paint, Arena, Player, () => DriveTest, gameplaySettings);
            sound = new BloomAudio(gameObject);
            ui = new BloomInterface(this);
            muted = PlayerPrefs.GetInt("Bloom.Muted", 0) != 0;
            sound.SetMuted(muted);
            HeavyUnlocked = PlayerPrefs.GetInt("Bloom.HeavyUnlocked", PlayerPrefs.GetInt("Bloom.BurstUnlocked", 0)) != 0;
            UseHeavy = HeavyUnlocked && PlayerPrefs.GetInt("Bloom.UseHeavy", 0) != 0;
            Combat.SetHeavyMelee(UseHeavy);

            Combat.Cue += OnCue;
            Player.Grabbed += _ => sound.Play(BloomCue.Grab);
            Player.Released += _ => sound.Play(BloomCue.Release,
                Mathf.Lerp(.35f, 1f, Mathf.InverseLerp(2f, 20f, Player.Velocity.magnitude)));
            Player.Dodged += _ => sound.Play(BloomCue.Dash);

            ShowTitle();
            if (Application.isEditor && startAtTownInEditor)
                StartRun(editorRunSeed);
        }

        private void Update()
        {
            if (DriveTest) return;
            Player.ReadInput(view, State == Phase.Inventory);
            if (State == Phase.Playing)
            {
                if (Player.InventoryPressed || ui.MousePressOnInventory())
                {
                    OpenInventory();
                    return;
                }
                if (Gear.HasAreaMap && (Player.MapPressed || ui.MousePressOnMap()))
                {
                    OpenMap();
                    return;
                }
                if (Player.PausePressed || ui.MousePressOnPause())
                {
                    Pause();
                    return;
                }

                accumulator += Mathf.Min(Time.unscaledDeltaTime, .067f);
                while (accumulator >= Tick)
                {
                    StepRun(Tick);
                    if (State != Phase.Playing)
                    {
                        accumulator = 0;
                        break;
                    }
                    accumulator -= Tick;
                }
            }
            else if (State == Phase.Departing)
                StepDeparture(Time.unscaledDeltaTime);
            else if (State == Phase.Route)
            {
                if (Player.MenuDirection != 0)
                    RouteSelection = Mathf.Clamp(RouteSelection + Player.MenuDirection, 0, Route.Options(LegIndex) - 1);
                if (Player.ConfirmPressed)
                    ChooseStop(RouteSelection);
            }
            else if (State == Phase.Paused)
            {
                if (Player.InventoryPressed) OpenInventory();
                else if (Player.MapPressed && Gear.HasAreaMap) OpenMap();
                else if (Player.ConfirmPressed || Player.PausePressed) Resume();
                else if (Player.BackPressed) ShowTitle();
            }
            else if (State == Phase.Map)
            {
                if (Player.MapPressed || Player.PausePressed || Player.BackPressed) CloseMap();
            }
            else if (State == Phase.Inventory)
                ReadInventoryInput();
            else if (Player.ConfirmPressed)
                StartRun();
            else if (State == Phase.Title && Player.LoadoutPressed)
                SwitchLoadout();
            else if (Player.BackPressed && State != Phase.Title)
                ShowTitle();

            Player.Present(State == Phase.Playing && Elapsed > 0 ? accumulator / Tick : 1f);
            UpdateCamera(Time.unscaledDeltaTime);
        }

        internal void StartRun()
        {
            StartRun(NextSeed());
        }

        internal void StartRun(int seed)
        {
            PrepareTrip(seed);
            ChooseStop(0);
        }

        private void PrepareTrip(int seed)
        {
            Route.Generate(seed);
            Player.Reset(Arena.Spawn, Arena.Floor, Arena.IsStreetMap);
            Combat.Reset(seed);
            Elapsed = 0f;
            UnlockedThisRun = false;
            swingBoost = 0f;
            weaponBoost = 1f;
            Gear.ResetRun();
            InventorySelection = 0;
            InventoryCell = Vector2Int.zero;
            CancelPacking();
            ApplyRunBonuses();
            LegIndex = 0;
            ShowRoute();
        }

#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal void StartSideTest(int seed, BloomStopKind kind = BloomStopKind.Relay)
        {
            PrepareTrip(seed);
            EnterStop(kind, Route.SeedAt(0, 0));
        }
#endif

        internal void ShowTitle()
        {
            Player.ClearInput();
            State = Phase.Title;
            paint.Root.gameObject.SetActive(false);
        }

        private void ShowRoute()
        {
            RouteSelection = 0;
            Player.ClearInput();
            State = Phase.Route;
            paint.Root.gameObject.SetActive(false);
        }

        internal void ChooseStop(int choice)
        {
            if (State != Phase.Route || choice < 0 || choice >= Route.Options(LegIndex)) return;
            int seed = Route.SeedAt(LegIndex, choice);
            Route.Record(LegIndex, choice);
            EnterStop(Route.StopAt(LegIndex, choice), seed);
        }

        private void EnterStop(BloomStopKind stop, int seed)
        {
            Stop = stop;
            accumulator = shake = takeoff = boardInput = announcementTime = 0f;
            Arena.Generate(seed, Stop);
            Player.EnterStop(Arena.Spawn, Player.Health, Arena.Floor, Arena.IsStreetMap);
            view.orthographicSize = Arena.IsStreetMap ? 11.1f : 8.7f;
            visitedAreas = 1 << Arena.AreaAt(Player.Position.x);
            Combat.BeginStop(seed, LegIndex, Stop);
            Fuel.Reset();
            Gear.BeginStop(seed);
            ApplyRunBonuses();
            Combat.Render();
            Arena.SetExitState(false, 0f);
            State = Phase.Playing;
            paint.Root.gameObject.SetActive(true);
            sound.Play(BloomCue.Start);
            SnapCamera();
        }

        internal void Pause()
        {
            if (State != Phase.Playing) return;
            Player.ClearInput();
            boardInput = 0;
            accumulator = 0;
            State = Phase.Paused;
        }

        internal void Resume()
        {
            if (State != Phase.Paused) return;
            Player.ClearInput();
            State = Phase.Playing;
        }

        internal void OpenMap()
        {
            if (!Gear.HasAreaMap || State is not (Phase.Playing or Phase.Paused or Phase.Inventory)) return;
            mapReturnState = State;
            CancelPacking();
            Pause();
            State = Phase.Map;
        }

        internal void CloseMap()
        {
            if (State != Phase.Map) return;
            Player.ClearInput();
            State = mapReturnState;
        }

        internal void OpenInventory()
        {
            if (State is not (Phase.Playing or Phase.Paused)) return;
            inventoryReturnState = State;
            Pause();
            InventoryOnGrid = Gear.EquipmentCount > 0;
            State = Phase.Inventory;
        }

        internal void CloseInventory()
        {
            if (State != Phase.Inventory) return;
            CancelPacking();
            Player.ClearInput();
            State = inventoryReturnState;
        }

        internal void InspectInventory(int index)
        {
            if (State == Phase.Inventory && index >= 0 && index < InventoryItemCount)
            {
                InventorySelection = index;
                InventoryOnGrid = false;
            }
        }

        internal void ActivateInventoryItem()
        {
            if (State != Phase.Inventory) return;
            if (HeldInventoryItem.HasValue)
            {
                if (InventoryOnGrid) DropInventoryAt(InventoryCell);
                else StashHeldItem();
                return;
            }
            if (InventoryOnGrid)
            {
                foreach (BloomItem packed in InventoryItems)
                {
                    if (!Gear.TryGetPlacement(packed, out var origin, out int rotation)) continue;
                    foreach (Vector2Int offset in Gear.Footprint(packed, rotation))
                    {
                        if (origin + offset != InventoryCell) continue;
                        BeginPacking(packed);
                        return;
                    }
                }
                return;
            }

            BloomItem item = InventoryItemAt(InventorySelection);
            if (item == BloomItem.AreaMap)
                OpenMap();
            else if (item == BloomItem.Repair)
            {
                if (Gear.UseRepair()) sound.Play(BloomCue.Fuel);
            }
            else BeginPacking(item);
        }

        internal bool BeginPacking(BloomItem item)
        {
            if (State != Phase.Inventory || HeldInventoryItem.HasValue) return false;
            if (item == BloomItem.Pouch)
            {
                if (!Gear.TryFindPouchPlacement(out Vector2Int position, out int rotation)) return false;
                InventoryCell = position;
                InventoryRotation = rotation;
            }
            else
            {
                if (Gear.OwnedRank(item) == 0) return false;
                InventoryRotation = 0;
                if (Gear.TryGetPlacement(item, out Vector2Int position, out int rotation))
                {
                    InventoryCell = position;
                    InventoryRotation = rotation;
                }
            }
            InventorySelection = InventoryIndexOf(item);
            HeldInventoryItem = item;
            InventoryOnGrid = true;
            return true;
        }

        internal void FocusInventoryCell(Vector2Int cell)
        {
            if (State != Phase.Inventory) return;
            RectInt bounds = InventoryGridBounds;
            InventoryCell = new Vector2Int(Mathf.Clamp(cell.x, bounds.xMin, bounds.xMax - 1),
                Mathf.Clamp(cell.y, bounds.yMin, bounds.yMax - 1));
            InventoryOnGrid = true;
        }

        internal void RotateInventoryPlacement()
        {
            if (State == Phase.Inventory && HeldInventoryItem.HasValue)
                InventoryRotation = (InventoryRotation + 1) % 4;
        }

        internal bool DropInventoryAt(Vector2Int cell)
        {
            if (State != Phase.Inventory || HeldInventoryItem is not BloomItem item ||
                !Gear.Place(item, cell, InventoryRotation)) return false;
            Vector2Int focus = item == BloomItem.Pouch ? cell + Gear.Footprint(item, InventoryRotation)[0] : cell;
            CancelPacking();
            FocusInventoryCell(focus);
            if (item != BloomItem.Pouch) ApplyRunBonuses();
            sound.Play(BloomCue.Dock);
            return true;
        }

        internal bool StashHeldItem()
        {
            if (State != Phase.Inventory || HeldInventoryItem is not BloomItem item) return false;
            CancelPacking();
            InventoryOnGrid = false;
            if (item != BloomItem.Pouch)
            {
                Gear.Stash(item);
                ApplyRunBonuses();
            }
            sound.Play(BloomCue.Dock);
            return true;
        }

        internal void CancelPacking()
        {
            if (HeldInventoryItem.HasValue && !Gear.IsBackpackCell(InventoryCell))
                InventoryCell = Vector2Int.zero;
            HeldInventoryItem = null;
            InventoryRotation = 0;
        }

        private void ReadInventoryInput()
        {
            if (Player.InventoryPressed)
            {
                CloseInventory();
                return;
            }
            if (Player.PausePressed || Player.BackPressed)
            {
                if (HeldInventoryItem.HasValue) CancelPacking();
                else CloseInventory();
                return;
            }

            if (Player.InventorySectionPressed) InventoryOnGrid = !InventoryOnGrid;
            if (Player.InventoryRotatePressed) RotateInventoryPlacement();
            var move = new Vector2Int(Player.MenuDirection, Player.InventoryVertical);
            if (move != Vector2Int.zero)
            {
                if (InventoryOnGrid) MoveInventoryFocus(move);
                else InspectInventory((InventorySelection + (move.y != 0 ? move.y : move.x) + InventoryItemCount) % InventoryItemCount);
            }
            if (Player.ConfirmPressed) ActivateInventoryItem();
        }

        private void MoveInventoryFocus(Vector2Int move)
        {
            Vector2Int cell = InventoryCell + move;
            if (HeldInventoryItem.HasValue)
            {
                FocusInventoryCell(cell);
                return;
            }

            RectInt bounds = Gear.BackpackBounds;
            for (; bounds.Contains(cell); cell += move)
            {
                if (!Gear.IsBackpackCell(cell)) continue;
                FocusInventoryCell(cell);
                return;
            }
        }

        internal void ToggleSound()
        {
            muted = !muted;
            sound.SetMuted(muted);
            PlayerPrefs.SetInt("Bloom.Muted", muted ? 1 : 0);
        }

        internal void SwitchLoadout()
        {
            if (State != Phase.Title || !HeavyUnlocked) return;
            UseHeavy = !UseHeavy;
            Combat.SetHeavyMelee(UseHeavy);
            if (!DriveTest)
                PlayerPrefs.SetInt("Bloom.UseHeavy", UseHeavy ? 1 : 0);
            sound.Play(BloomCue.Dock);
        }

        internal void StepRun(float dt)
        {
            if (State != Phase.Playing) return;

            Elapsed += dt;
            announcementTime = Mathf.Max(0, announcementTime - dt);
            Player.Step(dt, Arena);
            visitedAreas |= 1 << Arena.AreaAt(Player.Position.x);
            if (DriveTest) PositionCamera(dt);
            Vector2 center = view.transform.position;
            var halfView = new Vector2(view.orthographicSize * view.aspect, view.orthographicSize);
            Combat.Step(dt, new Rect(center - halfView, 2f * halfView), Gear.ShotgunRank, Gear.HasHammer);
            if (Player.Health > 0)
            {
                Fuel.Step(dt);
                Gear.UpdateNearby();
            }
            Arena.SetExitState(Combat.StopCleared, 0f);

            boardInput = Player.ConsumeInteract() ? BoardBuffer : Mathf.Max(0, boardInput - dt);
            if (Player.Health <= 0)
            {
                Fuel.CancelSiphon();
                Player.ClearInput();
                State = Phase.Lost;
            }
            else if (boardInput > 0 && NearExit && Combat.StopCleared)
            {
                Player.Board();
                sound.Play(BloomCue.Dock);
                departureStart = cameraPosition;
                State = Phase.Departing;
            }
            else if (boardInput > 0)
            {
                if (Fuel.TryStartSiphon())
                {
                    boardInput = 0f;
                    return;
                }
                bool hadAreaMap = Gear.HasAreaMap;
                var action = Gear.TryUse();
                if (action != BloomCaseAction.None)
                {
                    boardInput = 0f;
                    if (action == BloomCaseAction.Opened)
                        sound.Play(BloomCue.Case);
                    else if (action == BloomCaseAction.Unlocked)
                        OnCue(hadAreaMap || !Gear.HasAreaMap ? BloomCue.MiniMapUnlocked : BloomCue.AreaMapUnlocked);
                    else
                    {
                        ApplyRunBonuses();
                        sound.Play(BloomCue.Level);
                    }
                }
            }
        }

        internal void StepDeparture(float dt)
        {
            if (State != Phase.Departing) return;
            bool final = LegIndex == BloomRoute.FinalLeg;
            float duration = final ? TakeoffDuration : TransferDuration;
            takeoff = Mathf.Min(duration, takeoff + dt);
            Arena.SetExitState(true, takeoff / duration);
            if (takeoff < duration) return;
            if (!final)
            {
                ApplyStopReward();
                LegIndex++;
                ShowRoute();
                return;
            }

            State = Phase.Won;
            if (!HeavyUnlocked)
            {
                HeavyUnlocked = UnlockedThisRun = true;
                if (!DriveTest)
                {
                    PlayerPrefs.SetInt("Bloom.HeavyUnlocked", 1);
                    PlayerPrefs.Save();
                }
            }
            sound.Play(BloomCue.Win);
        }

        private int NextSeed()
        {
            int seed;
            do seed = seeds.Next(10000, 100000);
            while (seed == Route.Seed);
            return seed;
        }

        internal bool VisitedArea(int area) => (visitedAreas & (1 << area)) != 0;

        private void ApplyStopReward()
        {
            switch (Stop)
            {
                case BloomStopKind.Relay:
                case BloomStopKind.Town:
                    Player.Restore(Player.StandardRecovery);
                    break;
                case BloomStopKind.Spillway:
                    swingBoost = .15f;
                    break;
                case BloomStopKind.Switchyard:
                    weaponBoost = 1.15f;
                    break;
                case BloomStopKind.Reservoir:
                    Player.Restore(Player.RepairHealing);
                    break;
            }
        }

        private void ApplyRunBonuses()
        {
            Player.SetRopePower(1f + swingBoost + Gear.SwingBonus + (Combat.Level - 1) * .055f);
            Player.SetDashRecoveryMultiplier(Gear.DashMultiplier);
            Combat.SetWeaponBoost(weaponBoost * Gear.MeleeRateMultiplier);
        }

        private void OnCue(BloomCue cue)
        {
            sound.Play(cue);
            if (cue == BloomCue.Hurt)
                shake = .22f;
            if (cue is BloomCue.Boss or BloomCue.Level or BloomCue.MiniMapUnlocked or BloomCue.AreaMapUnlocked)
            {
                announcement = cue;
                announcementTime = cue == BloomCue.Boss ? 3.5f : 2.2f;
            }
            if (cue == BloomCue.Level)
                ApplyRunBonuses();
        }

        private void SnapCamera()
        {
            cameraVelocity = Vector2.zero;
            cameraPosition = CameraTarget();
            UpdateCamera(0f);
        }

        private Vector2 CameraTarget()
        {
            var position = Player.Position;
            float halfWidth = view.orthographicSize * view.aspect;
            if (Arena.IsStreetMap)
            {
                Vector2 lead = State == Phase.Playing ? Vector2.ClampMagnitude(Player.Velocity * .15f, 2.8f) : Vector2.zero;
                float widthPadding = Mathf.Min(halfWidth, (Arena.Right - Arena.Left) * .5f);
                float heightPadding = Mathf.Min(view.orthographicSize, (Arena.Ceiling - Arena.Floor) * .5f);
                return new Vector2(Mathf.Clamp(position.x + lead.x, Arena.Left + widthPadding, Arena.Right - widthPadding),
                    Mathf.Clamp(position.y + lead.y, Arena.Floor + heightPadding, Arena.Ceiling - heightPadding));
            }

            float ahead = State == Phase.Playing ? Mathf.Clamp(Player.Velocity.x * .20f, -3.4f, 3.4f) : 0;
            float mid = (Arena.Left + Arena.Right) * .5f;
            float slack = Mathf.Max(0f, (Arena.Right - Arena.Left) * .5f - halfWidth + 2f);
            float x = Mathf.Clamp(position.x + ahead, mid - slack, mid + slack);
            float climb = State == Phase.Playing ? Mathf.Clamp(Player.Velocity.y * .11f, -1.6f, 1.6f) : 0f;
            float y = Mathf.Clamp(position.y + 1.35f + climb, Arena.Floor + 6.2f, Arena.Ceiling - 5.5f);
            return new Vector2(x, y);
        }

        internal void UpdateCamera(float dt)
        {
            PositionCamera(dt);
            Arena.UpdateView();
            Combat.Render();
            Fuel.Present();
            Gear.Present();
        }

        private void PositionCamera(float dt)
        {
            if (State == Phase.Departing || State == Phase.Won)
            {
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(takeoff / .69f));
                cameraPosition = Vector2.Lerp(departureStart, Arena.AircraftPosition + new Vector2(1f, 1.8f), blend);
                cameraVelocity = Vector2.zero;
            }
            else if (dt > 0)
                cameraPosition = Vector2.SmoothDamp(cameraPosition, CameraTarget(), ref cameraVelocity, .18f, Mathf.Infinity, dt);
            shake = Mathf.Max(0f, shake - dt);
            var impact = new Vector2(Mathf.Sin(shake * 131), Mathf.Sin(shake * 166)) * (shake * .4f);
            Vector2 center = cameraPosition + impact;
            view.transform.position = new Vector3(center.x, center.y, -10f);
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus && Player != null && !DriveTest)
                Pause();
        }

        private void OnGUI()
        {
            if (ui != null)
                ui.Draw();
        }

        private void OnDestroy()
        {
            if (paint != null) paint.Dispose();
            if (sound != null) sound.Dispose();
            if (ui != null) ui.Dispose();
            if (ownsTheme && Theme != null) Destroy(Theme);
        }
    }
}
