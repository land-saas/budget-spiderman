using UnityEngine;

namespace Bloom
{
    internal enum BloomToolbarAction { None, Repair, Pouch }

    [DisallowMultipleComponent]
    public sealed class BloomGame : MonoBehaviour
    {
        internal enum Phase { Title, Playing, Paused, Departing, Lost, Won, Map, Inventory }

        private const float Tick = 1f / 120f;
        private const float TakeoffDuration = 2.1f;
        internal const float ExitRange = 3.25f;
        private const float BoardBuffer = .24f;
        internal const int InventoryModuleCount = BloomGear.PackableItemCount;
        private static readonly BloomItem[] InventoryItems =
        {
            BloomItem.Reel, BloomItem.Coil, BloomItem.Capacitor, BloomItem.Shotgun, BloomItem.Crowbar, BloomItem.FireAxe,
            BloomItem.Pistol, BloomItem.Carbine,
            BloomItem.Repair, BloomItem.MiniMap, BloomItem.AreaMap,
            BloomItem.Pouch, BloomItem.PouchSquare, BloomItem.PouchStrip, BloomItem.PouchTee
        };

        [Header("Project Assets")]
        [SerializeField, Tooltip("Edit the theme asset to change colors and visual prefabs.")]
        private BloomTheme theme;
        [SerializeField, Tooltip("Fallback Crosswind layout used when scene authoring is disabled.")]
        private BloomTownDefinition townDefinition;
        [SerializeField, Tooltip("Movement, combat, fuel, and encounter tuning for the trip.")]
        private BloomGameplaySettings gameplaySettings;

        [Header("Editor Playtest")]
        [SerializeField, Tooltip("Enter Crosswind immediately when pressing Play in the Unity Editor.")]
        private bool startAtTownInEditor;
        [SerializeField, Tooltip("The run seed used by Start At Town In Editor and the town layout preview.")]
        private int editorRunSeed = 28417;

        private bool ownsTheme;
        private BloomTownDefinition sceneTownDefinition;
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
        private bool toolbarMouseCaptured;
        private readonly System.Random seeds = new System.Random();

        internal BloomTheme Theme { get; private set; }
        internal BloomTownDefinition TownAsset => townDefinition;
        internal int EditorRunSeed => editorRunSeed;
        internal BloomTownScene SceneTown => GetComponentInChildren<BloomTownScene>(true);
        internal BloomArena Arena { get; private set; }
        internal BloomPlayer Player { get; private set; }
        internal BloomCombat Combat { get; private set; }
        internal BloomFuel Fuel { get; private set; }
        internal BloomGear Gear { get; private set; }
        internal int RunSeed { get; private set; }
        internal Phase State { get; private set; }
        internal int InventorySelection { get; private set; }
        internal bool InventoryOnGrid { get; private set; }
        internal BloomItem? InventoryFocusedItem => !InventoryOnGrid && IsVisibleInventoryIndex(InventorySelection)
            ? InventoryItems[InventorySelection] : null;
        internal int StashCount
        {
            get
            {
                int count = 0;
                foreach (BloomItem item in InventoryItems)
                    if (Gear.IsStashed(item)) count++;
                return count;
            }
        }
        internal bool MinimapVisible { get; private set; } = true;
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
                if (HeldInventoryItem is not BloomItem item || !BloomGear.IsPouch(item)) return bounds;
                int reach = Gear.PouchReach(item);
                int horizontalRoom = Mathf.Min(reach, Gear.MaximumBackpackWidth - bounds.width);
                int verticalRoom = Mathf.Min(reach, Gear.MaximumBackpackHeight - bounds.height);
                return new RectInt(bounds.xMin - horizontalRoom, bounds.yMin - verticalRoom,
                    bounds.width + 2 * horizontalRoom, bounds.height + 2 * verticalRoom);
            }
        }
        internal const int InventoryPouchIndex = InventoryModuleCount + 3;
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
        internal bool AirdropAnnounced { get; private set; }
        internal float AnnouncementOpacity => Mathf.Clamp01(announcementTime * 2.5f);
        internal bool DriveTest { get; set; }
#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal bool IsTestRun { get; private set; }
#endif
#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal BloomInterface InterfaceForTest => ui;
#endif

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
            BloomTownScene sceneTown = SceneTown;
            if (sceneTown != null && sceneTown.isActiveAndEnabled)
                sceneTownDefinition = sceneTown.Capture(townDefinition, transform);
            Arena = new BloomArena(paint, sceneTownDefinition != null ? sceneTownDefinition : townDefinition);
            Player = new BloomPlayer(paint, gameplaySettings);
            Combat = new BloomCombat(paint, Arena, Player, gameplaySettings);
            Fuel = new BloomFuel(paint, Arena, Player, Combat, gameplaySettings);
            Gear = new BloomGear(paint, Arena, Player, () => DriveTest, gameplaySettings);
#if UNITY_EDITOR || BLOOM_PLAYTEST
            Gear.IsTestRun = () => IsTestRun;
#endif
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
            BloomToolbarAction toolbar = BloomToolbarAction.None;
            if (State == Phase.Playing && Input.GetMouseButtonDown(0))
            {
                toolbar = ui.ToolbarActionAt(Input.mousePosition);
                toolbarMouseCaptured = ui.IsToolbarPointer(Input.mousePosition);
            }
            else if (toolbarMouseCaptured && !Input.GetMouseButton(0))
                toolbarMouseCaptured = false;
            Player.ReadInput(view, State == Phase.Inventory, suppressMouseGrapple: toolbarMouseCaptured);
            if (State == Phase.Playing)
            {
                ReadPlayingShortcuts(toolbar);
                if (State != Phase.Playing) return;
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
#if UNITY_EDITOR || BLOOM_PLAYTEST
            EndTestRun();
#endif
            ResetRun(seed);
            EnterStop(BloomStopKind.Town, BloomRoute.CrosswindSeed(seed));
        }

        private void ResetRun(int seed)
        {
            RunSeed = seed;
            Player.Reset(Arena.Spawn, Arena.Floor, Arena.IsStreetMap);
            Combat.Reset(seed);
            Elapsed = 0f;
            UnlockedThisRun = false;
            Gear.ResetRun();
            InventorySelection = -1;
            InventoryCell = Vector2Int.zero;
            CancelPacking();
        }

#if UNITY_EDITOR || BLOOM_PLAYTEST
        private bool CanUseTestTools => IsTestRun && State is Phase.Playing or Phase.Paused or Phase.Inventory or Phase.Map;

        internal void StartTestRun(int seed)
        {
            IsTestRun = true;
            ResetRun(seed);
            EnterStop(BloomStopKind.Town, BloomRoute.CrosswindSeed(seed));
            Combat.StartTestSession();
            Combat.SetHeavyMelee(false);
        }

        private void EndTestRun()
        {
            if (!IsTestRun) return;
            IsTestRun = false;
            Combat.EndTestSession();
            Combat.SetHeavyMelee(UseHeavy);
        }

        internal bool EquipTestWeapon(BloomItem weapon, bool heavy = false)
        {
            if (!CanUseTestTools || !Gear.EquipTestWeapon(weapon)) return false;
            CancelPacking();
            Combat.SetHeavyMelee(weapon == BloomItem.Hammer && heavy);
            ApplyRunBonuses();
            return true;
        }

        internal void SetTestThreat(int? tier)
        {
            if (CanUseTestTools) Combat.SetTestThreat(tier);
        }

        internal void SetTestWaves(bool enabled)
        {
            if (CanUseTestTools) Combat.SetTestWaves(enabled);
        }

        internal bool SpawnTestTarget(BloomTestTarget target) => CanUseTestTools && Combat.SpawnTestTarget(target);

        internal void ClearTestTargets()
        {
            if (CanUseTestTools) Combat.ClearTestTargets();
        }

        internal void RefillTestPlayer()
        {
            if (!CanUseTestTools) return;
            Player.RefillTestResources();
            Combat.RefillTestMagazines();
        }

        internal void GrantTestLevel()
        {
            if (CanUseTestTools) Combat.GrantTestLevel();
        }

        internal bool CallTestAirdrop() => CanUseTestTools && Gear.CallAirdrop(Combat.Level);

        internal void FillTestFuel()
        {
            if (CanUseTestTools) Combat.CollectFuel(Combat.FuelRequired - Combat.Fuel);
        }

        internal bool GiveTestItem(BloomItem item)
        {
            if (!CanUseTestTools || !Gear.GiveTestItem(item)) return false;
            ApplyRunBonuses();
            return true;
        }

        internal void StartSideTest(int seed, BloomStopKind kind = BloomStopKind.Relay)
        {
            EndTestRun();
            ResetRun(seed);
            EnterStop(kind, BloomRoute.CrosswindSeed(seed));
        }
#endif

        internal void ShowTitle()
        {
#if UNITY_EDITOR || BLOOM_PLAYTEST
            EndTestRun();
#endif
            Player.ClearInput();
            State = Phase.Title;
            paint.Root.gameObject.SetActive(false);
        }

        private void EnterStop(BloomStopKind stop, int seed)
        {
            Stop = stop;
            accumulator = shake = takeoff = boardInput = announcementTime = 0f;
            Arena.Generate(seed, Stop);
            Player.EnterStop(Arena.Spawn, Player.Health, Arena.Floor, Arena.IsStreetMap);
            view.orthographicSize = Arena.IsStreetMap ? 11.1f : 8.7f;
            Combat.BeginStop(seed, 0, Stop);
            Fuel.Reset(seed);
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
            if (!InventoryOnGrid && !IsVisibleInventoryIndex(InventorySelection))
                InventorySelection = StashIndexAt(0);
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
            if (State == Phase.Inventory && IsVisibleInventoryIndex(index))
            {
                InventorySelection = index;
                InventoryOnGrid = false;
            }
        }

        internal int StashIndexAt(int row)
        {
            if (row < 0) return -1;
            for (int i = 0; i < InventoryItems.Length; i++)
                if (Gear.IsStashed(InventoryItems[i]) && row-- == 0) return i;
            return -1;
        }

        private bool IsVisibleInventoryIndex(int index) => index >= 0 && index < InventoryItems.Length &&
            (index >= InventoryModuleCount && index < InventoryPouchIndex || Gear.IsStashed(InventoryItems[index]));

        internal void ToggleInventorySection()
        {
            if (State != Phase.Inventory) return;
            InventoryOnGrid = !InventoryOnGrid;
            if (!InventoryOnGrid && !IsVisibleInventoryIndex(InventorySelection))
            {
                int firstStashed = StashIndexAt(0);
                InventorySelection = firstStashed >= 0 ? firstStashed : InventoryModuleCount;
            }
        }

        internal void MoveInventorySelection(int direction)
        {
            if (State != Phase.Inventory || InventoryOnGrid || direction == 0) return;
            int stashCount = StashCount;
            int count = stashCount + InventoryPouchIndex - InventoryModuleCount;
            int row = 0;
            while (row < count && SideIndexAt(row, stashCount) != InventorySelection) row++;
            int next = row == count ? (direction > 0 ? 0 : count - 1) :
                (row + (direction > 0 ? 1 : -1) + count) % count;
            InspectInventory(SideIndexAt(next, stashCount));
        }

        private int SideIndexAt(int row, int stashCount) => row < stashCount
            ? StashIndexAt(row) : InventoryModuleCount + row - stashCount;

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

            if (InventoryFocusedItem is not BloomItem item) return;
            if (item == BloomItem.AreaMap)
                OpenMap();
            else if (item == BloomItem.MiniMap)
                ToggleMinimap();
            else if (item == BloomItem.Repair)
                UseRepair();
            else BeginPacking(item);
        }

        internal bool BeginPacking(BloomItem item)
        {
            if (State != Phase.Inventory || HeldInventoryItem.HasValue) return false;
            if (BloomGear.IsPouch(item))
            {
                if (!Gear.TryFindPouchPlacement(item, out Vector2Int position, out int rotation)) return false;
                InventoryCell = position;
                InventoryRotation = rotation;
            }
            else
            {
                if (Gear.OwnedRank(item) == 0) return false;
                InventoryRotation = 0;
                if (Gear.TryGetPlacement(item, out Vector2Int position, out int rotation) ||
                    BloomGear.IsWeapon(item) && Gear.TryFindWeaponPlacement(item, out position, out rotation))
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
            bool patch = BloomGear.IsPouch(item);
            Vector2Int focus = patch ? cell + Gear.Footprint(item, InventoryRotation)[0] : cell;
            CancelPacking();
            FocusInventoryCell(focus);
            if (!patch) ApplyRunBonuses();
            sound.Play(BloomCue.Dock);
            return true;
        }

        internal bool StashHeldItem()
        {
            if (State != Phase.Inventory || HeldInventoryItem is not BloomItem item) return false;
            CancelPacking();
            InventoryOnGrid = false;
            if (!BloomGear.IsPouch(item))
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

            if (Player.InventorySectionPressed) ToggleInventorySection();
            if (Player.InventoryRotatePressed) RotateInventoryPlacement();
            var move = new Vector2Int(Player.MenuDirection, Player.InventoryVertical);
            if (move != Vector2Int.zero)
            {
                if (InventoryOnGrid) MoveInventoryFocus(move);
                else MoveInventorySelection(move.y != 0 ? move.y : move.x);
            }
            if (Player.ConfirmPressed) ActivateInventoryItem();
        }

        private void ReadPlayingShortcuts(BloomToolbarAction clickedItem)
        {
            if (clickedItem != BloomToolbarAction.None) ActivateToolbar(clickedItem);
            else if (Player.InventoryPressed) OpenInventory();
            else if (Player.MapPressed) OpenMap();
            else if (Player.MinimapPressed) ToggleMinimap();
            else if (Player.PouchPressed) ActivateToolbar(BloomToolbarAction.Pouch);
            else if (Player.RepairPressed) ActivateToolbar(BloomToolbarAction.Repair);
        }

        internal bool ActivateToolbar(BloomToolbarAction action)
        {
            if (State != Phase.Playing) return false;
            switch (action)
            {
                case BloomToolbarAction.Repair: return UseRepair();
                case BloomToolbarAction.Pouch when Gear.PendingPouch is BloomItem patch &&
                    Gear.TryFindPouchPlacement(patch, out _, out _):
                    OpenInventory();
                    return BeginPacking(patch);
                default: return false;
            }
        }

        internal bool ToggleMinimap()
        {
            if (!Gear.HasMiniMap || !Arena.IsStreetMap) return false;
            MinimapVisible = !MinimapVisible;
            return true;
        }

        private bool UseRepair()
        {
            if (!Gear.UseRepair()) return false;
            sound.Play(BloomCue.Fuel);
            return true;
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
            if (DriveTest) PositionCamera(dt);
            Vector2 center = view.transform.position;
            var halfView = new Vector2(view.orthographicSize * view.aspect, view.orthographicSize);
            BloomItem? melee = Gear.EquippedMelee;
            Combat.Step(dt, new Rect(center - halfView, 2f * halfView), Gear.RangedRank, melee,
                Gear.OwnedRank(melee.GetValueOrDefault()), Gear.EquippedRanged);
            if (Player.Health > 0)
            {
                Fuel.Step(dt);
                if (Gear.Step(dt)) sound.Play(BloomCue.AirdropLand);
            }
            Arena.SetExitState(Combat.StopCleared, 0f);

            boardInput = Player.ConsumeInteract() ? BoardBuffer : Mathf.Max(0, boardInput - dt);
            if (Player.Health <= 0)
            {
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
                bool hadAreaMap = Gear.HasAreaMap;
                var action = Gear.TryUse();
                if (action != BloomCaseAction.None)
                {
                    boardInput = 0f;
                    if (action is BloomCaseAction.Opened or BloomCaseAction.Dismissed)
                        sound.Play(BloomCue.Case);
                    else if (action == BloomCaseAction.Unlocked)
                        OnCue(hadAreaMap || !Gear.HasAreaMap ? BloomCue.MiniMapUnlocked : BloomCue.AreaMapUnlocked);
                    else if (action == BloomCaseAction.Used)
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
            takeoff = Mathf.Min(TakeoffDuration, takeoff + dt);
            Arena.SetExitState(true, takeoff / TakeoffDuration);
            if (takeoff < TakeoffDuration) return;

            State = Phase.Won;
            bool grantsUnlock = !HeavyUnlocked;
#if UNITY_EDITOR || BLOOM_PLAYTEST
            grantsUnlock &= !IsTestRun;
#endif
            if (grantsUnlock)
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
            while (seed == RunSeed);
            return seed;
        }

        private void ApplyRunBonuses()
        {
            BloomItem? melee = Gear.EquippedMelee;
            Combat.SetMeleeLoadout(melee, Gear.OwnedRank(melee.GetValueOrDefault()));
            Combat.SetRangedLoadout(Gear.EquippedRanged);
            Player.SetRopePower(1f + Gear.SwingBonus + (Combat.Level - 1) * .055f);
            Player.SetDashRecoveryMultiplier(Gear.DashMultiplier);
            Combat.SetWeaponBoost(Gear.MeleeRateMultiplier);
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
            {
                ApplyRunBonuses();
                AirdropAnnounced = State == Phase.Playing && Arena.IsStreetMap && Gear.CallAirdrop(Combat.Level);
            }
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
            bool showWeapons = State is Phase.Playing or Phase.Paused or Phase.Inventory or Phase.Map;
            BloomItem? gun = showWeapons ? Gear.EquippedRanged : null;
            Player.PresentWeapons(showWeapons ? Gear.EquippedMelee : null, gun,
                (Combat.MeleeDirection, Combat.MeleeAttackProgress, Combat.HeavyMelee),
                (Combat.RangedDirection, Combat.RangedRecoil, Combat.RangedAimBlend, Combat.RangedReloadProgress),
                twoHandedGun: gun is BloomItem item && Gear.HandCost(item) > 1);
            Arena.UpdateView();
            Combat.Render(Player.RangedMuzzlePosition);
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
            if (sceneTownDefinition != null) Destroy(sceneTownDefinition);
        }
    }
}
