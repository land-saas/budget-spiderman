using System;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomPlayer
    {
        internal const float Radius = .36f;
        internal const float GrappleRange = 10.5f;
        internal const float StreetGrappleRange = 16f;
        private const float MaxSpeed = 24f;
        private const float GroundContactTolerance = .001f;
        private const float StreetMovementTolerance = .0005f;
        private const float BodyHeight = .78f;
        private const float InputWindow = .13f;
        private const float DividerRadius = Radius + .0375f;
        private const float DividerSkin = .002f;
        private const float DividerRebound = .32f;
        private const float MinimumAnchorDistanceSquared = .08f * .08f;

        private readonly Transform model;
        private readonly BloomShape capsule, heldHammer, heldCrowbar, heldFireAxe;
        private readonly HeldGun shotgun, pistol, carbine;
        private readonly BloomShape nearGrip, farGrip;
        private readonly SpriteRenderer shotgunMuzzle, carbineMuzzle;
        private readonly Sprite[] shotgunMuzzleFrames, carbineMuzzleFrames;
        private readonly BloomShape carbineCasing;
        private readonly BloomShape rope;
        private readonly Transform ropeTip;
        private readonly BloomTheme theme;
        private readonly BloomGameplaySettings settings;
        private readonly Vector3 capsuleScale, hammerScale, crowbarScale, fireAxeScale;
        private readonly Vector3 nearGripScale, farGripScale;

        private readonly struct HeldGun
        {
            internal readonly BloomShape Shape;
            internal readonly Vector3 Scale;
            internal readonly Vector2? BarrelTip;

            internal HeldGun(BloomShape shape)
            {
                Shape = shape;
                Scale = shape.transform.localScale;
                BarrelTip = shape.transform.TryGetComponent(out SpriteRenderer renderer) && renderer.sprite != null
                    ? BloomItemArt.RightTip(renderer.sprite) : null;
            }
        }

        private Vector2 worldAim, stickAim, lastMouse, streetMove, swingSteerInput;
        private Vector2 shotOrigin, shotDirection, previousRopeTip;
        private Vector2 streetFacing = Vector2.right;
        private float move, facing = 1f, dashBuffer, dashCooldown, dashTime, dashProtection, hurtTime;
        private float staminaWait;
        private float ropeBuffer, ropeLength, targetLength, ropeAge, winchSpeed, swingMomentum, dashMomentum, rescanAt;
        private float shotDistance;
        private float ropePower = 1f;
        private float dashRecoveryMultiplier = 1f;
        private float swingOrbitDirection = 1f;
        private float weaponFacing = 1f;
        private float streetAirCarry;
        private bool grappleRecharged, ropeHeld, ignoreRope, interactQueued, hookHit;
        private bool attackQueued, shotgunQueued, gamepadShotgunHeld;
        private bool mouseInitialized, gamepadAvailable, isStreetMap, reversingSwing;
        private GamepadLayout padLayout;
        private int menuStickDirection, menuDpadDirection, inventoryStickDirection, dpadVerticalDirection;

        internal event Action<Vector2> Grabbed, Released, Dodged;

        internal Vector2 Position { get; private set; }
        internal Vector2 PreviousPosition { get; private set; }
        internal Vector2 Velocity { get; private set; }
        internal Vector2 Aim { get; private set; } = Vector2.right;
        internal Vector2? RangedMuzzlePosition { get; private set; }
        internal Vector2? CurrentAnchor { get; private set; }
        internal bool RopeInFlight { get; private set; }
        internal Vector2 RopeTipPosition { get; private set; }
        internal (Vector2 Start, Vector2 End)? HookTravel { get; private set; }
        internal bool Attached => CurrentAnchor.HasValue;
        internal bool Grounded { get; private set; }
        internal bool StreetAirborne { get; private set; }
        internal bool DashReady => dashCooldown <= 0f && Stamina >= 1f;
        internal int MaxStamina { get; private set; }
        internal bool CanIncreaseStaminaCapacity => Health > 0 && MaxStamina < BloomGameplaySettings.DashMovement.StaminaLimit;
        internal float Stamina { get; private set; }
        internal float StaminaFraction => Stamina / MaxStamina;
        internal float DashRecoverySeconds => Mathf.Max(settings.Dash.Duration, settings.Dash.Cooldown * dashRecoveryMultiplier);
        internal float DashLaunchSpeed => settings.Dash.LaunchSpeed;
        internal float CurrentGrappleRange => Grapple.Reach;
        internal bool SwingMomentumActive { get; private set; }
        internal bool CarryingSwingMomentum => !Attached && swingMomentum > 0f;
        internal float SwingCharge => Mathf.Clamp01(SwingReleaseVelocity.magnitude / SwingSpeedLimit);
        internal Vector2 SwingReleaseVelocity
        {
            get
            {
                if (!Attached) return Vector2.zero;
                Vector2 tangent = Perpendicular((Position - CurrentAnchor.Value).normalized);
                return tangent * Vector2.Dot(Velocity, tangent);
            }
        }
        internal bool DashStriking { get; private set; }
        internal int StrikeId { get; private set; }
        internal int MaxHealth { get; private set; }
        internal bool CanIncreaseHealthCapacity => Health > 0 && MaxHealth < BloomGameplaySettings.CombatTuning.HeartLimit;
        internal int Health { get; private set; }
        internal float HealthFraction => (float)Health / MaxHealth;
        internal int StandardRecovery => settings.Combat.StandardRecovery;
        internal int RepairHealing => 1;
        internal float HurtFlash => Mathf.Clamp01(hurtTime / settings.Combat.HitProtectionTime);
        internal bool ControllerActive { get; private set; }
        internal bool PausePressed { get; private set; }
        internal bool ConfirmPressed { get; private set; }
        internal bool BackPressed { get; private set; }
        internal bool LoadoutPressed { get; private set; }
        internal bool MapPressed { get; private set; }
        internal bool MinimapPressed { get; private set; }
        internal bool RepairPressed { get; private set; }
        internal bool PouchPressed { get; private set; }
        internal bool InventoryPressed { get; private set; }
        internal bool InventoryRotatePressed { get; private set; }
        internal bool InventorySectionPressed { get; private set; }
        internal bool ShotgunPressed => shotgunQueued;
        internal bool RangedTriggerHeld { get; private set; }
        internal bool AttackHeld { get; private set; }
        internal int InventoryVertical { get; private set; }
        internal int MenuDirection { get; private set; }
        private BloomGameplaySettings.GrappleTuning Grapple => isStreetMap ? settings.Street.Grapple : settings.Side.Grapple;
        private float SwingSpeedLimit => Mathf.Min(MaxSpeed, Grapple.SpeedLimit * ropePower);
        private float SwingTravelSpeed => settings.Combat.SwingTravelSpeed;
        private bool RecoveringFromHit => hurtTime > 0f && hurtTime > settings.Combat.HitProtectionTime - .22f;
        private Vector2 SwingSteering => isStreetMap ? streetMove : Vector2.right * move;

        internal BloomPlayer(BloomPaint paint, BloomGameplaySettings settings = null)
        {
            this.settings = BloomGameplaySettings.Resolve(settings);
            theme = paint.Theme;
            rope = paint.Stroke(paint.Root, "Tension line", BloomVisualKind.Rope, Vector2.zero, Vector2.right, .045f, 34);
            ropeTip = paint.GrappleHook(paint.Root, "Rope Tip", 37);
            model = paint.Group(paint.Root, "Player");
            var size = new Vector2(.70f, BodyHeight);
            capsule = paint.Placeholder(model, "Player Body", BloomVisualKind.Player,
                Vector2.up * (size.y * .5f - Radius), size, 43);
            capsuleScale = capsule.transform.localScale;
            heldHammer = paint.Placeholder(model, "Equipped Hammer", BloomVisualKind.Hammer,
                Vector2.zero, Vector2.one * .93f, 44);
            heldCrowbar = paint.Placeholder(model, "Equipped Crowbar", BloomVisualKind.Crowbar,
                Vector2.zero, Vector2.one * 1.13f, 44);
            heldFireAxe = paint.Placeholder(model, "Equipped Fire Axe", BloomVisualKind.FireAxe,
                Vector2.zero, Vector2.one * 1.32f, 44);
            shotgun = new HeldGun(paint.Placeholder(model, "Equipped Shotgun", BloomVisualKind.Shotgun,
                Vector2.zero, Vector2.one * 1.42f, 45));
            pistol = new HeldGun(paint.Placeholder(model, "Equipped Pistol", BloomVisualKind.Pistol,
                Vector2.zero, Vector2.one * .88f, 45));
            carbine = new HeldGun(paint.Placeholder(model, $"Equipped {BloomGear.Name(BloomItem.Carbine)}", BloomVisualKind.Carbine,
                Vector2.zero, Vector2.one * 1.58f, 45));
            nearGrip = paint.Placeholder(model, "Weapon Grip Near", BloomVisualKind.WeaponGrip,
                Vector2.zero, Vector2.one * .28f, 46);
            farGrip = paint.Placeholder(model, "Weapon Grip Far", BloomVisualKind.WeaponGrip,
                Vector2.zero, Vector2.one * .26f, 46);
            nearGripScale = nearGrip.transform.localScale;
            farGripScale = farGrip.transform.localScale;
            shotgunMuzzleFrames = theme.ShotgunMuzzleFrames;
            carbineMuzzleFrames = theme.CarbineMuzzleFrames;
            shotgunMuzzle = MakeMuzzle(paint, "Shotgun Muzzle Flash", shotgunMuzzleFrames);
            carbineMuzzle = MakeMuzzle(paint, "Carbine Muzzle Flash", carbineMuzzleFrames);
            carbineCasing = paint.Segment(model, "Carbine Ejected Casing", Vector2.zero, Vector2.right,
                .06f, BloomPaint.Gold, 47);
            hammerScale = heldHammer.transform.localScale;
            crowbarScale = heldCrowbar.transform.localScale;
            fireAxeScale = heldFireAxe.transform.localScale;
            PresentWeapons(null, null);
            Reset(Vector2.zero);
        }

        internal void Reset(Vector2 spawn, float floor = 0f, bool streetMap = false)
        {
            MaxHealth = settings.Combat.StartingHearts;
            MaxStamina = settings.Dash.StartingStamina;
            EnterStop(spawn, MaxHealth, floor, streetMap);
        }

        internal void EnterStop(Vector2 spawn, int carriedHealth, float floor = 0f, bool streetMap = false)
        {
            ClearInput();
            model.gameObject.SetActive(true);
            Position = spawn;
            worldAim = spawn + new Vector2(1f, .8f);
            Velocity = Vector2.zero;
            Aim = Vector2.right;
            Health = Mathf.Clamp(carriedHealth, 0, MaxHealth);
            CurrentAnchor = null;
            grappleRecharged = SwingMomentumActive = DashStriking = Grounded = false;
            facing = weaponFacing = 1f;
            StrikeId = 0;
            dashCooldown = dashTime = dashProtection = hurtTime = ropeAge = 0f;
            Stamina = MaxStamina;
            staminaWait = 0f;
            swingMomentum = dashMomentum = winchSpeed = ropeLength = targetLength = 0f;
            streetAirCarry = 0f;
            StreetAirborne = false;
            ropePower = dashRecoveryMultiplier = 1f;
            swingOrbitDirection = 1f;
            reversingSwing = false;
            streetFacing = Vector2.right;
            ChangeMapMode(streetMap);
            if (!streetMap) UpdateGroundContact(floor);
            PreviousPosition = Position;
            RopeTipPosition = previousRopeTip = Position;
            Present(1f);
        }

        internal void Board()
        {
            ClearInput();
            CurrentAnchor = null;
            SwingMomentumActive = DashStriking = false;
            StreetAirborne = false;
            streetAirCarry = swingMomentum = 0f;
            model.gameObject.SetActive(false);
            PresentWeapons(null, null);
            Present(1f);
        }

        internal void SetRopePower(float multiplier)
        {
            ropePower = Mathf.Clamp(multiplier, 1f, 1.60f);
        }

        internal void SetDashRecoveryMultiplier(float multiplier)
        {
            float previous = DashRecoverySeconds;
            dashRecoveryMultiplier = Mathf.Clamp(multiplier, .55f, 1f);
            dashCooldown *= DashRecoverySeconds / previous;
        }

        internal void ClearInput()
        {
            // A click that activates a menu button should stay in the menu.
            ignoreRope = ropeHeld || Input.GetMouseButton(0) || ReadGamepadRope();
            move = dashBuffer = ropeBuffer = 0f;
            CancelRopeShot();
            HookTravel = null;
            stickAim = streetMove = Vector2.zero;
            ropeHeld = interactQueued = PausePressed = ConfirmPressed = BackPressed = LoadoutPressed = false;
            MapPressed = InventoryPressed = InventoryRotatePressed = InventorySectionPressed = false;
            MinimapPressed = RepairPressed = PouchPressed = false;
            attackQueued = shotgunQueued = false;
            RangedTriggerHeld = AttackHeld = false;
            MenuDirection = InventoryVertical = 0;
        }

        internal bool ConsumeInteract()
        {
            bool interact = interactQueued;
            interactQueued = false;
            return interact;
        }

        internal bool ConsumeAttack()
        {
            bool attack = attackQueued;
            attackQueued = false;
            return attack;
        }

        internal bool ConsumeShotgun()
        {
            bool attack = ShotgunPressed;
            shotgunQueued = false;
            return attack;
        }

        internal void ReadInput(Camera camera, bool inventoryOpen = false, bool suppressMouseGrapple = false)
        {
            UpdateGamepadLayout();
            bool left = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool right = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
            bool down = isStreetMap && (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow));
            bool up = isStreetMap && (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow));
            bool menuLeft = Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow);
            bool menuRight = Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow);
            bool keyboardDash = Input.GetKeyDown(KeyCode.Space);
            bool keyboardInteract = Input.GetKeyDown(KeyCode.E);
            bool attackPressed = Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(1);
            bool keyboardAttackHeld = Input.GetKey(KeyCode.F) || Input.GetMouseButton(1);
            bool keyboardShotgun = Input.GetKeyDown(KeyCode.Q);
            bool keyboardRangedHeld = Input.GetKey(KeyCode.Q);
            bool keyboardPause = Input.GetKeyDown(KeyCode.Escape);
            bool keyboardConfirm = keyboardDash || Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.KeypadEnter);
            bool keyboardLoadout = Input.GetKeyDown(KeyCode.Tab);
            bool keyboardMap = Input.GetKeyDown(KeyCode.M) || Input.GetKeyDown(KeyCode.Alpha3);
            bool keyboardMinimap = Input.GetKeyDown(KeyCode.Alpha2);
            bool keyboardRepair = Input.GetKeyDown(KeyCode.Alpha1);
            bool keyboardPouch = Input.GetKeyDown(KeyCode.Alpha4);
            bool keyboardInventory = Input.GetKeyDown(KeyCode.I) || Input.GetKeyDown(KeyCode.Alpha5);
            bool inventoryUp = inventoryOpen && (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow));
            bool inventoryDown = inventoryOpen && (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow));
            bool keyboardRotate = inventoryOpen && (Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(1));
            bool mouseHeld = Input.GetMouseButton(0);
            bool mousePressed = Input.GetMouseButtonDown(0);
            Vector2 mouseScreen = Input.mousePosition;
            bool mouseMoved = mouseInitialized && (mouseScreen - lastMouse).sqrMagnitude > 4f;
            lastMouse = mouseScreen;
            mouseInitialized = true;

            float padStickX = 0f, padStickY = 0f, padDpadX = 0f, padDpadY = 0f, inventoryStickY = 0f;
            Vector2 rightStick = Vector2.zero;
            bool padRope = false, padDash = false, padInteract = false;
            bool padPause = false, padBack = false, padLoadout = false, padMap = false, padInventory = false;
            bool padShotgun = false, padAttackHeld = false;
            if (gamepadAvailable)
            {
                bool playStation = padLayout == GamepadLayout.PlayStation;
                bool macDriver = padLayout == GamepadLayout.MacDriver;
                padStickX = Input.GetAxisRaw("Bloom Left X");
                if (isStreetMap && !up && !down)
                    padStickY = Input.GetAxisRaw("Vertical");
                padDpadX = Input.GetAxisRaw("Bloom D-Pad X");
                padDpadY = -Input.GetAxisRaw("Bloom D-Pad Y");
                if (inventoryOpen)
                    inventoryStickY = -Input.GetAxisRaw("Vertical");
                rightStick = padLayout switch
                {
                    GamepadLayout.PlayStation => new Vector2(Input.GetAxisRaw("Bloom Axis 3"), -Input.GetAxisRaw("Bloom Axis 6")),
                    GamepadLayout.MacDriver => new Vector2(Input.GetAxisRaw("Bloom Axis 3"), -Input.GetAxisRaw("Bloom Axis 4")),
                    _ => new Vector2(Input.GetAxisRaw("Bloom Axis 4"), -Input.GetAxisRaw("Bloom Axis 5"))
                };
                if (rightStick.sqrMagnitude < .24f * .24f)
                    rightStick = Vector2.zero;
                padRope = ReadGamepadRope();
                KeyCode south = playStation ? KeyCode.JoystickButton1 : macDriver ? KeyCode.JoystickButton16 : KeyCode.JoystickButton0;
                KeyCode west = playStation ? KeyCode.JoystickButton0 : macDriver ? KeyCode.JoystickButton18 : KeyCode.JoystickButton2;
                KeyCode start = playStation ? KeyCode.JoystickButton9 : macDriver ? KeyCode.JoystickButton9 : KeyCode.JoystickButton7;
                KeyCode east = playStation ? KeyCode.JoystickButton2 : macDriver ? KeyCode.JoystickButton17 : KeyCode.JoystickButton1;
                KeyCode north = playStation ? KeyCode.JoystickButton3 : macDriver ? KeyCode.JoystickButton19 : KeyCode.JoystickButton3;
                padDash = Input.GetKeyDown(south);
                padInteract = Input.GetKeyDown(west);
                padPause = Input.GetKeyDown(start);
                padBack = Input.GetKeyDown(east);
                padLoadout = Input.GetKeyDown(north);
                padAttackHeld = Input.GetKey(north);
                padMap = Input.GetKeyDown(macDriver ? KeyCode.JoystickButton13 : KeyCode.JoystickButton4);
                padInventory = Input.GetKeyDown(playStation ? KeyCode.JoystickButton11 : macDriver
                    ? KeyCode.JoystickButton12 : KeyCode.JoystickButton9);
                padShotgun = padLayout switch
                {
                    GamepadLayout.PlayStation => Input.GetKey(KeyCode.JoystickButton6),
                    GamepadLayout.MacDriver => Input.GetAxisRaw("Bloom Axis 5") > .35f,
                    _ => Input.GetAxisRaw("Bloom Left Trigger") > .35f || Input.GetAxisRaw("Bloom Axis 3") < -.45f
                };
            }

            bool mainPressed = attackPressed || padLoadout;
            bool rangedPressed = keyboardShotgun || padShotgun && !gamepadShotgunHeld;
            // A hold begins with a fresh press, so closing an overlay cannot start continuous fire.
            AttackHeld = !inventoryOpen && (AttackHeld || mainPressed) && (keyboardAttackHeld || padAttackHeld);
            RangedTriggerHeld = !inventoryOpen && (RangedTriggerHeld || rangedPressed) && (keyboardRangedHeld || padShotgun);
            if (!inventoryOpen)
            {
                attackQueued |= mainPressed;
                shotgunQueued |= rangedPressed;
            }
            gamepadShotgunHeld = padShotgun;

            float padMove = RemapStick(padStickX, .18f);
            Vector2 padStreetMove = Vector2.ClampMagnitude(new Vector2(padMove, padStickY), 1f);
            bool keyboardMoving = left || right || up || down;
            int stickEdge = MenuEdge(padStickX, ref menuStickDirection);
            int dpadEdge = MenuEdge(padDpadX, ref menuDpadDirection);
            int verticalStick = MenuEdge(inventoryStickY, ref inventoryStickDirection);
            int verticalDpad = MenuEdge(padDpadY, ref dpadVerticalDirection);
            InventoryVertical = inventoryUp || inventoryDown ? (inventoryDown ? 1 : 0) - (inventoryUp ? 1 : 0)
                : inventoryOpen ? (verticalDpad != 0 ? verticalDpad : verticalStick) : 0;
            int padMenuDirection = dpadEdge != 0 ? dpadEdge : stickEdge;
            MenuDirection = menuLeft || menuRight ? (menuRight ? 1 : 0) - (menuLeft ? 1 : 0) : padMenuDirection;

            if (keyboardMoving || keyboardDash || keyboardInteract || keyboardPause || keyboardConfirm || keyboardLoadout || keyboardMap ||
                keyboardMinimap || keyboardRepair || keyboardPouch ||
                keyboardInventory || keyboardRotate || keyboardShotgun || inventoryUp || inventoryDown ||
                mousePressed || mouseMoved || attackPressed)
                ControllerActive = false;
            else if (padStreetMove.sqrMagnitude > .08f * .08f || rightStick != Vector2.zero || padRope || padDash || padInteract ||
                padPause || padBack || padLoadout || padMap || padInventory || padShotgun ||
                padMenuDirection != 0 || verticalDpad != 0 || InventoryVertical != 0)
                ControllerActive = true;

            float horizontal = (right ? 1f : 0f) - (left ? 1f : 0f);
            move = left || right ? horizontal : padMove;
            streetMove = keyboardMoving
                ? Vector2.ClampMagnitude(new Vector2(horizontal, (up ? 1f : 0f) - (down ? 1f : 0f)), 1f)
                : padStreetMove;
            stickAim = rightStick;
            if (camera)
                worldAim = camera.ScreenToWorldPoint(new Vector3(mouseScreen.x, mouseScreen.y, -camera.transform.position.z));
            SetRopeHeld(padRope || (!suppressMouseGrapple && mouseHeld), !suppressMouseGrapple && mousePressed);
            if (keyboardDash || padDash)
                dashBuffer = InputWindow;
            interactQueued |= keyboardInteract || padInteract;
            PausePressed = keyboardPause || padPause;
            ConfirmPressed = keyboardConfirm || padDash;
            BackPressed = keyboardPause || padBack;
            LoadoutPressed = keyboardLoadout || padLoadout;
            MapPressed = keyboardMap || padMap;
            MinimapPressed = keyboardMinimap || !inventoryOpen && verticalDpad < 0;
            RepairPressed = keyboardRepair || !inventoryOpen && verticalDpad > 0;
            PouchPressed = keyboardPouch || !inventoryOpen && dpadEdge > 0;
            InventoryPressed = keyboardInventory || padInventory;
            InventoryRotatePressed = keyboardRotate || (inventoryOpen && padLoadout);
            InventorySectionPressed = inventoryOpen && (keyboardLoadout || padInteract);
        }

        internal void SetTestInput(float move, Vector2 worldAim, bool ropeHeld, bool dashPressed = false,
            bool interact = false, bool melee = false, bool shotgun = false,
            bool rangedHeld = false, bool attackHeld = false)
        {
            this.move = Mathf.Clamp(move, -1f, 1f);
            streetMove = Vector2.right * this.move;
            this.worldAim = worldAim;
            ControllerActive = false;
            SetRopeHeld(ropeHeld, false);
            if (dashPressed)
                dashBuffer = InputWindow;
            interactQueued |= interact;
            attackQueued |= melee;
            shotgunQueued |= shotgun;
            RangedTriggerHeld = rangedHeld;
            AttackHeld = attackHeld;
        }

        internal void SetTestStreetInput(Vector2 move, Vector2 worldAim, bool ropeHeld, bool dashPressed = false,
            bool interact = false, bool melee = false, bool shotgun = false,
            bool rangedHeld = false, bool attackHeld = false)
        {
            SetTestInput(move.x, worldAim, ropeHeld, dashPressed, interact, melee, shotgun, rangedHeld, attackHeld);
            streetMove = Vector2.ClampMagnitude(move, 1f);
        }

        private void SetRopeHeld(bool held, bool pressed)
        {
            if (ignoreRope)
            {
                if (!held)
                    ignoreRope = false;
                held = pressed = false;
            }
            if (pressed || held && !ropeHeld)
                ropeBuffer = InputWindow;
            if (!held && ropeHeld)
                ropeBuffer = 0f;
            ropeHeld = held;
        }

        private enum GamepadLayout { Standard, PlayStation, MacDriver }

        private void UpdateGamepadLayout()
        {
            float now = Time.unscaledTime;
            if (now < rescanAt)
                return;
            rescanAt = now + 1f;
            gamepadAvailable = false;
            padLayout = GamepadLayout.Standard;
            foreach (string name in Input.GetJoystickNames())
            {
                if (string.IsNullOrWhiteSpace(name))
                    continue;
                gamepadAvailable = true;
                if (name.IndexOf("DualShock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) >= 0)
                    padLayout = GamepadLayout.PlayStation;
                if ((Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer) &&
                    name.IndexOf("360", StringComparison.OrdinalIgnoreCase) >= 0)
                    padLayout = GamepadLayout.MacDriver;
                break;
            }
        }

        private bool ReadGamepadRope()
        {
            if (!gamepadAvailable)
                return false;
            if (padLayout == GamepadLayout.PlayStation)
                return Input.GetKey(KeyCode.JoystickButton7) || Input.GetKey(KeyCode.JoystickButton5);
            if (padLayout == GamepadLayout.MacDriver)
                return Input.GetAxisRaw("Bloom Axis 6") > .35f || Input.GetKey(KeyCode.JoystickButton14);
            return Input.GetAxisRaw("Bloom Right Trigger") > .35f ||
                   Input.GetAxisRaw("Bloom Axis 6") > .45f ||
                   Input.GetKey(KeyCode.JoystickButton5);
        }

        private static float RemapStick(float value, float deadZone)
        {
            return Mathf.Sign(value) * Mathf.InverseLerp(deadZone, 1f, Mathf.Abs(value));
        }

        private static int MenuEdge(float value, ref int heldDirection)
        {
            // Hysteresis keeps a stick near its threshold from sending repeated menu actions.
            int direction = value >= .56f ? 1 : value <= -.56f ? -1 :
                Mathf.Abs(value) <= .32f ? 0 : heldDirection;
            int edge = direction == heldDirection ? 0 : direction;
            heldDirection = direction;
            return edge;
        }

        internal bool Hurt(int damage, Vector2 source)
        {
            if (Health <= 0 || damage <= 0 || hurtTime > 0f || dashProtection > 0f)
                return false;
            Health = Mathf.Max(0, Health - damage);
            hurtTime = settings.Combat.HitProtectionTime;
            if (Attached)
                ReleaseRope(true);
            CancelRopeShot();
            Vector2 repel = Position - source;
            if (isStreetMap)
            {
                Vector2 direction = repel.sqrMagnitude > .015f * .015f ? repel.normalized : -StreetHeading();
                Velocity = direction * Mathf.Max(6.5f, Velocity.magnitude * .52f);
                if (StreetAirborne) streetAirCarry = Mathf.Max(streetAirCarry, .22f);
            }
            else
            {
                float horizontal = Mathf.Abs(repel.x) < .015f ? -facing : repel.x;
                Velocity = new Vector2(Mathf.Sign(horizontal) * Mathf.Max(6.5f, Mathf.Abs(Velocity.x) * .52f), 6f);
            }
            dashTime = swingMomentum = dashMomentum = 0f;
            SwingMomentumActive = DashStriking = false;
            Grounded = isStreetMap && !StreetAirborne;
            return true;
        }

#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal void RefillTestResources()
        {
            Restore(MaxHealth);
            Stamina = MaxStamina;
            staminaWait = dashCooldown = hurtTime = 0f;
        }
#endif

        internal void Restore(int amount)
        {
            Health = Mathf.Clamp(Health + Mathf.Max(0, amount), 0, MaxHealth);
        }

        internal bool IncreaseHealthCapacity()
        {
            if (!CanIncreaseHealthCapacity) return false;
            MaxHealth++;
            Health++;
            return true;
        }

        internal bool IncreaseStaminaCapacity()
        {
            if (!CanIncreaseStaminaCapacity) return false;
            MaxStamina++;
            Stamina++;
            return true;
        }

        internal void Step(float dt, BloomArena arena)
        {
            HookTravel = null;
            ChangeMapMode(arena.IsStreetMap);
            PreviousPosition = Position;
            hurtTime = Mathf.Max(0f, hurtTime - dt);
            dashProtection = Mathf.Max(0f, dashProtection - dt);
            dashCooldown = Mathf.Max(0f, dashCooldown - dt);
            float rechargeTime = Mathf.Max(0f, dt - staminaWait);
            staminaWait = Mathf.Max(0f, staminaWait - dt);
            Stamina = Mathf.Min(MaxStamina, Stamina + rechargeTime * settings.Dash.StaminaPerSecond);
            swingMomentum = Mathf.Max(0f, swingMomentum - dt);
            dashMomentum = Mathf.Max(0f, dashMomentum - dt);
            streetAirCarry = Mathf.Max(0f, streetAirCarry - dt);
            if (Mathf.Abs(move) > .04f)
                facing = Mathf.Sign(move);
            if (isStreetMap && streetMove.sqrMagnitude > .01f)
                streetFacing = streetMove.normalized;

            if (isStreetMap)
                UpdateStreetFlight(arena);
            else
                UpdateGroundContact(arena.Floor);
            if (!ropeHeld)
            {
                if (Attached) ReleaseRope(false);
                if (RopeInFlight) CancelRopeShot();
            }

            RefreshAim();
            if (dashBuffer > 0f)
            {
                if (!isStreetMap && Grounded)
                    TakeOff();
                else if (DashReady)
                    Dash();
            }
            if (!Attached && !RopeInFlight && dashTime <= 0f && !ignoreRope && ropeHeld && ropeBuffer > 0f)
                FireRope();
            if (RopeInFlight)
                AdvanceRopeShot(arena, dt);

            if (dashTime > 0f)
                dashTime = Mathf.Max(0f, dashTime - dt);
            else if (isStreetMap)
            {
                AccelerateOnStreet(dt);
                AssistRoofLanding(arena, dt);
            }
            else
                Accelerate(arena, dt);

            Vector2 motion = Attached ? Swing(dt) : Velocity * dt;
            bool hitStreetSolid = false;
            if (isStreetMap)
                hitStreetSolid = MoveOnStreet(arena, motion);
            else
                ApplyBounds(arena, MoveThroughDividers(arena, motion));
            if (Attached)
                ResolveRope(arena, hitStreetSolid);
            if (isStreetMap)
                UpdateStreetFlight(arena);
            else
            {
                UpdateGroundContact(arena.Floor);
                if (Grounded) swingMomentum = 0f;
            }
            if (RopeInFlight && !RopePathClear(arena, Position, RopeTipPosition, StreetAirborne))
                CancelRopeShot();

            RefreshAim();
            bool canStrike = isStreetMap || !Grounded;
            SwingMomentumActive = canStrike && dashTime <= 0f && (Attached || swingMomentum > 0f) &&
                HasSwingTravel(dt);
            float dashSpeed = DashStriking ? 8.25f : 10.25f;
            DashStriking = canStrike && (dashTime > 0f || !SwingMomentumActive && dashMomentum > 0f &&
                Velocity.sqrMagnitude >= dashSpeed * dashSpeed);
            dashBuffer = Mathf.Max(0f, dashBuffer - dt);
            ropeBuffer = Mathf.Max(0f, ropeBuffer - dt);
        }

        private void ChangeMapMode(bool streetMap)
        {
            if (isStreetMap != streetMap)
            {
                isStreetMap = streetMap;
                capsule.transform.localPosition = streetMap ? Vector2.zero : Vector2.up * (BodyHeight * .5f - Radius);
            }
            if (streetMap) Grounded = !StreetAirborne;
        }

        private void UpdateStreetFlight(BloomArena arena)
        {
            // A released swing stays above the houses until the player has a safe place to land.
            StreetAirborne = Attached || streetAirCarry > 0f ||
                (StreetAirborne && !arena.Street.Walkable(Position, Radius));
            Grounded = !StreetAirborne;
        }

        private void AssistRoofLanding(BloomArena arena, float dt)
        {
            if (!StreetAirborne || Attached || streetAirCarry > 0f || Velocity.sqrMagnitude > 4.25f * 4.25f)
                return;

            Vector2 exit = arena.Street.RoofExit(Position, Radius) - Position;
            if (exit.sqrMagnitude < .00001f)
                return;

            Vector2 direction = exit.normalized;
            float towardExit = Vector2.Dot(Velocity, direction);
            if (towardExit < 4.5f)
                Velocity += direction * Mathf.Min(4.5f - towardExit, 58f * dt);
        }

        private bool HasSwingTravel(float dt)
        {
            float required = SwingTravelSpeed * dt;
            Vector2 travel = Position - PreviousPosition;
            if (!Attached)
                return travel.sqrMagnitude >= required * required;

            Vector2 radial = (Position - CurrentAnchor.Value).normalized;
            return Mathf.Abs(Vector2.Dot(travel, Perpendicular(radial))) >= required;
        }

        private Vector2 StreetHeading()
        {
            return streetMove.sqrMagnitude > .01f ? streetMove.normalized :
                Velocity.sqrMagnitude > .25f ? Velocity.normalized : streetFacing;
        }

        private void RefreshAim()
        {
            bool assisted = ControllerActive && stickAim == Vector2.zero;
            Vector2 direction = ControllerActive ? stickAim : worldAim - Position;
            if (assisted || direction.sqrMagnitude < .001f)
                direction = isStreetMap ? StreetHeading() : new Vector2(facing * .70f, .71f);
            Aim = direction.normalized;
        }

        private void FireRope()
        {
            RopeInFlight = true;
            hookHit = false;
            shotOrigin = RopeTipPosition = previousRopeTip = Position;
            shotDirection = Aim;
            shotDistance = ropeBuffer = 0f;
        }

        private void CancelRopeShot()
        {
            RopeInFlight = false;
            ropeBuffer = 0f;
        }

        internal void RegisterHookHit()
        {
            hookHit = true;
            HookTravel = null;
        }

        private void AdvanceRopeShot(BloomArena arena, float dt)
        {
            float range = CurrentGrappleRange;
            float reachSquared = range * range;
            float advance = Mathf.Min(Grapple.ShotSpeed * dt, range - shotDistance);
            Vector2 from = RopeTipPosition;
            previousRopeTip = from;
            if (advance <= 0f || !RopePathClear(arena, Position, from, StreetAirborne))
            {
                CancelRopeShot();
                return;
            }

            Vector2? closest = null;
            bool reachesFacade = false;
            if (arena.Street != null && arena.Street.TryFindHouseEdge(from, from + shotDirection * advance,
                out float fraction, StreetAirborne ? (Position, MinimumAnchorDistanceSquared) : null))
            {
                reachesFacade = true;
                advance *= fraction;
                Vector2 facade = from + shotDirection * advance;
                if (CanLatchToFacade(arena.Street, from, facade, reachSquared))
                    closest = facade;
            }

            bool blocked = !closest.HasValue && !CanExtendRope(arena, from, from + shotDirection * advance, reachSquared);
            float clearDistance = advance;
            if (blocked)
            {
                // Obstacles and targets share one swept interval, so an anchor behind a wall loses to the wall.
                float blockedDistance = advance;
                clearDistance = 0f;
                for (int i = 0; i < 10; i++)
                {
                    float middle = (clearDistance + blockedDistance) * .5f;
                    if (CanExtendRope(arena, from, from + shotDirection * middle, reachSquared))
                        clearDistance = middle;
                    else
                        blockedDistance = middle;
                }
            }

            float firstHit = closest.HasValue ? advance : clearDistance + .0001f;
            float radiusSquared = Grapple.LatchRadius * Grapple.LatchRadius;
            foreach (Vector2 candidate in arena.Street?.PointAnchors ?? arena.Anchors)
            {
                Vector2 fromPlayer = candidate - Position;
                Vector2 fromOrigin = candidate - shotOrigin;
                if (fromPlayer.sqrMagnitude > reachSquared || fromPlayer.sqrMagnitude < MinimumAnchorDistanceSquared ||
                    fromOrigin.sqrMagnitude > reachSquared || Vector2.Dot(fromOrigin, shotDirection) <= 0f)
                    continue;

                Vector2 offset = candidate - from;
                float along = Vector2.Dot(offset, shotDirection);
                float acrossSquared = Mathf.Max(0f, offset.sqrMagnitude - along * along);
                if (acrossSquared > radiusSquared)
                    continue;
                float halfChord = Mathf.Sqrt(radiusSquared - acrossSquared);
                float contact = Mathf.Max(0f, along - halfChord);
                if (along + halfChord < 0f || contact > clearDistance || contact >= firstHit)
                    continue;
                Vector2 hit = from + shotDirection * contact;
                if (!RopePathClear(arena, Position, candidate, StreetAirborne) ||
                    !RopePathClear(arena, hit, candidate, StreetAirborne))
                    continue;
                firstHit = contact;
                closest = candidate;
            }

            // The anchor snap is visual. Only the distance the tip actually flew can hit an enemy.
            float traveled = closest.HasValue ? firstHit : clearDistance;
            if (!hookHit && traveled > 0f)
                HookTravel = (from, from + shotDirection * traveled);

            if (closest.HasValue)
            {
                RopeTipPosition = closest.Value;
                CancelRopeShot();
                AttachRope(arena, closest.Value);
                return;
            }

            shotDistance += clearDistance;
            RopeTipPosition = shotOrigin + shotDirection * shotDistance;
            if (blocked || reachesFacade || shotDistance >= range - .0001f)
                CancelRopeShot();
        }

        private bool CanLatchToFacade(BloomStreetLayout street, Vector2 from, Vector2 facade, float reachSquared)
        {
            float distanceSquared = (facade - Position).sqrMagnitude;
            if (distanceSquared < MinimumAnchorDistanceSquared || distanceSquared > reachSquared ||
                !street.ClearPath(from, facade, ignoreRoofs: true) ||
                !street.ClearPath(Position, facade, ignoreRoofs: true))
                return false;

            // The exact endpoint touches solid roof. Check for occlusion just before that endpoint.
            Vector2 approach = Vector2.MoveTowards(facade, Position, .002f);
            return StreetAirborne || street.ClearPath(Position, approach);
        }

        private bool CanExtendRope(BloomArena arena, Vector2 from, Vector2 tip, float reachSquared) =>
            tip.x >= arena.Left && tip.x <= arena.Right && tip.y >= arena.Floor && tip.y <= arena.Ceiling &&
            (tip - Position).sqrMagnitude <= reachSquared &&
            RopePathClear(arena, from, tip, StreetAirborne) && RopePathClear(arena, Position, tip, StreetAirborne);

        private bool RopePathClear(BloomArena arena, Vector2 start, Vector2 end, bool ignoreRoofs) =>
            isStreetMap ? arena.Street.ClearPath(start, end, ignoreRoofs) : arena.ClearPath(start, end);

        private void Dash()
        {
            float sideHeading = Mathf.Abs(move) <= .04f && Mathf.Abs(Velocity.x) > .5f
                ? Mathf.Sign(Velocity.x) : facing;
            Vector2 direction = isStreetMap ? StreetHeading() : Vector2.right * sideHeading;
            if (Attached)
                ReleaseRope(true);
            CancelRopeShot();

            Velocity = direction * Mathf.Clamp(Velocity.magnitude, DashLaunchSpeed, settings.Dash.MaximumSpeed);
            dashTime = settings.Dash.Duration;
            dashProtection = settings.Dash.Invulnerability;
            dashCooldown = DashRecoverySeconds;
            Stamina -= 1f;
            staminaWait = settings.Dash.StaminaRechargeDelay;
            if (StreetAirborne) streetAirCarry = Mathf.Max(streetAirCarry, dashTime);
            swingMomentum = 0f;
            dashMomentum = .40f;
            dashBuffer = 0f;
            grappleRecharged = false;
            SwingMomentumActive = false;
            DashStriking = true;
            StrikeId++;
            Dodged?.Invoke(Position);
        }

        private void TakeOff()
        {
            if (Attached)
                ReleaseRope(true);

            float horizontal = Velocity.x;
            if (Mathf.Abs(move) > .01f)
                horizontal = Mathf.MoveTowards(horizontal, move * settings.Side.RunSpeed, 2.8f);
            Velocity = new Vector2(horizontal, settings.Side.HopSpeed);
            Grounded = false;
            dashBuffer = 0f;
        }

        private void UpdateGroundContact(float floor)
        {
            float height = floor + Radius;
            Grounded = Position.y <= height + GroundContactTolerance && Velocity.y <= 0f;
            if (!Grounded)
                return;

            Position = new Vector2(Position.x, height);
            Velocity = new Vector2(Velocity.x, 0f);
        }

        private void AccelerateOnStreet(float dt)
        {
            if (Attached)
                return;

            Vector2 desired = streetMove * settings.Street.RunSpeed;
            if (swingMomentum <= 0f && dashMomentum <= 0f)
            {
                float rate = RecoveringFromHit ? 15f : desired.sqrMagnitude > .01f ? settings.Street.RunAcceleration : settings.Street.Braking;
                Velocity = Vector2.MoveTowards(Velocity, desired, rate * dt);
                return;
            }

            if (desired.sqrMagnitude < .01f)
            {
                float drag = CarryingSwingMomentum ? settings.Street.SwingCoastDrag : 5f;
                Velocity = Vector2.MoveTowards(Velocity, Vector2.zero, drag * dt);
                return;
            }

            // Turning adjusts carry speed without snapping a released swing back to walking speed.
            Vector2 direction = streetMove.normalized;
            float along = Vector2.Dot(Velocity, direction);
            bool swingCarry = CarryingSwingMomentum;
            Vector2 side = Vector2.MoveTowards(Velocity - direction * along, Vector2.zero, (swingCarry ? 8f : 15f) * dt);
            float speed = desired.magnitude;
            float steering = swingCarry ? (along > speed ? settings.Street.SwingCoastDrag : 18f) : (along > speed ? 5f : 25f);
            along = Mathf.MoveTowards(along, speed, steering * dt);
            Vector2 adjusted = direction * along + side;
            Velocity = swingCarry ? Vector2.ClampMagnitude(adjusted, Mathf.Max(Velocity.magnitude, speed)) : adjusted;
        }

        private void Accelerate(BloomArena arena, float dt)
        {
            float vx = Velocity.x;
            if (!Attached)
            {
                float drift = settings.Side.RunSpeed * move;
                if (Grounded)
                {
                    float acceleration = Mathf.Abs(move) < .01f ? settings.Side.Braking : settings.Side.RunAcceleration;
                    if (Mathf.Abs(move) >= .01f && Mathf.Sign(vx) == Mathf.Sign(drift) && Mathf.Abs(vx) > Mathf.Abs(drift))
                        acceleration = 15f;
                    vx = Mathf.MoveTowards(vx, drift, acceleration * dt);
                }
                else if (Mathf.Abs(move) < .01f)
                    vx *= 1f - .22f * dt;
                else if (Mathf.Sign(vx) != Mathf.Sign(drift) || Mathf.Abs(vx) < Mathf.Abs(drift))
                    vx = Mathf.MoveTowards(vx, drift, (RecoveringFromHit ? 8f : 18f) * dt);
            }

            float leftPull = EdgeWeight(Position.x - arena.Left, 2.7f);
            float rightPull = EdgeWeight(arena.Right - Position.x, 2.7f);
            vx += dt * (leftPull * (27f + Mathf.Max(0f, -vx) * 1.4f) -
                        rightPull * (27f + Mathf.Max(0f, vx) * 1.4f));

            float highPull = EdgeWeight(arena.Ceiling - Position.y, 2.3f);
            float gravity = settings.Side.Gravity;
            float verticalForce = Grounded && !Attached ? 0f :
                -(Attached ? gravity * .92f : gravity) - highPull * (19f + Mathf.Max(0f, Velocity.y) * 1.3f);
            Velocity = Vector2.ClampMagnitude(new Vector2(vx, Velocity.y + verticalForce * dt), MaxSpeed);
        }

        private static float EdgeWeight(float distance, float band)
        {
            return Mathf.Clamp01((band - distance) / (band - Radius));
        }

        private void AttachRope(BloomArena arena, Vector2 anchor)
        {
            CurrentAnchor = anchor;
            ropeAge = 0f;
            ropeBuffer = 0f;
            ropeLength = Vector2.Distance(anchor, Position);
            targetLength = Mathf.Max(.68f, ropeLength * .82f);
            Vector2 tangent = Perpendicular((Position - anchor).normalized);
            swingSteerInput = SwingSteering;
            reversingSwing = false;
            float carry = Vector2.Dot(Velocity, tangent);
            float steer = Vector2.Dot(swingSteerInput, tangent);
            float preferred = Mathf.Abs(steer) > .15f || isStreetMap ? steer : tangent.x * facing;
            swingOrbitDirection = Mathf.Sign(Mathf.Abs(carry) > .35f ? carry : preferred);
            if (isStreetMap)
            {
                StreetAirborne = true;
                Grounded = false;
                Vector2 probe = tangent * swingOrbitDirection * .95f;
                if (!arena.Street.Walkable(Position + probe, Radius, ignoreRoofs: true) &&
                    arena.Street.Walkable(Position - probe, Radius, ignoreRoofs: true))
                    swingOrbitDirection = -swingOrbitDirection;
            }
            else if (Grounded && anchor.y > Position.y + .35f)
            {
                // Reel in enough to clear the floor without granting an instant jump on attachment.
                float floorClearance = Mathf.Max(ropeLength * .68f, anchor.y - Position.y - .38f);
                targetLength = Mathf.Max(.68f, Mathf.Min(targetLength, floorClearance));
            }
            if (dashCooldown > 0f && !grappleRecharged)
            {
                dashCooldown = Mathf.Max(0f, dashCooldown - .19f * dashRecoveryMultiplier);
                grappleRecharged = true;
            }
            Grabbed?.Invoke(Position);
        }

        private void ReleaseRope(bool waitForRelease)
        {
            if (!Attached)
                return;

            swingMomentum = 0f;
            if (!waitForRelease)
            {
                // The winch changes the rope length, but does not add an outward launch.
                Velocity = SwingReleaseVelocity;
                float speed = Velocity.magnitude;
                if (speed >= SwingTravelSpeed && (isStreetMap || !Grounded || Velocity.y > 0f))
                {
                    float earned = Mathf.InverseLerp(SwingTravelSpeed, SwingSpeedLimit, speed);
                    swingMomentum = Mathf.Lerp(.40f, Grapple.MaximumCarryTime, earned);
                }
            }
            if (isStreetMap)
                streetAirCarry = Mathf.Max(streetAirCarry, Mathf.Max(swingMomentum, settings.Street.RoofClearanceTime));
            CurrentAnchor = null;
            ropeAge = 0f;
            if (waitForRelease)
            {
                ignoreRope |= ropeHeld;
                ropeBuffer = 0f;
            }
            Released?.Invoke(Position);
        }

        private Vector2 Swing(float dt)
        {
            Vector2 radial = Position - CurrentAnchor.Value;
            if (radial.sqrMagnitude < .001f)
                return Velocity * dt;

            ropeAge += dt;
            float reelRate = Mathf.SmoothStep(0f, Grapple.ReelSpeed, Mathf.Clamp01(ropeAge / .24f));
            float reeledLength = Mathf.MoveTowards(ropeLength, targetLength, reelRate * dt);
            winchSpeed = (reeledLength - ropeLength) / dt;
            ropeLength = reeledLength;
            Vector2 tangent = Perpendicular(radial.normalized);
            PumpSwing(tangent, dt);
            Velocity = Vector2.ClampMagnitude(Velocity, MaxSpeed);

            Vector2 next = radial + Velocity * dt;
            if (next.sqrMagnitude > ropeLength * ropeLength)
                return next.normalized * ropeLength - radial;
            return Velocity * dt;
        }

        private void PumpSwing(Vector2 tangent, float dt)
        {
            Vector2 input = SwingSteering;
            float steer = Vector2.Dot(input, tangent);
            float tangentialSpeed = Vector2.Dot(Velocity, tangent);
            float forward = tangentialSpeed * swingOrbitDirection;
            if ((input - swingSteerInput).sqrMagnitude > .42f * .42f)
            {
                // A new opposing command can brake. A fixed input does not reverse each time the tangent turns.
                swingSteerInput = input;
                reversingSwing = steer * swingOrbitDirection < -.58f && forward > .9f;
            }

            if (reversingSwing)
            {
                if (forward > .85f)
                {
                    Velocity -= tangent * (swingOrbitDirection * Mathf.Min(forward, 26f * ropePower * dt));
                    return;
                }
                swingOrbitDirection = -swingOrbitDirection;
                reversingSwing = false;
            }
            else if (forward < -1.2f || (Mathf.Abs(tangentialSpeed) < .52f && Mathf.Abs(steer) > .32f))
                swingOrbitDirection = Mathf.Sign(forward < -1.2f ? tangentialSpeed : steer);

            BloomGameplaySettings.GrappleTuning grapple = Grapple;
            float hold = Mathf.Clamp01(ropeAge / grapple.ThrustRampTime);
            float automatic = Mathf.SmoothStep(grapple.InitialThrust, grapple.FullHoldThrust, hold);
            float thrust = automatic + Mathf.Max(0f, steer * swingOrbitDirection) * grapple.DirectionalThrust;
            float remaining = Mathf.Clamp01((SwingSpeedLimit - tangentialSpeed * swingOrbitDirection) / 5.5f);
            Velocity += tangent * (swingOrbitDirection * thrust * ropePower * remaining * dt);
        }

        private static Vector2 Perpendicular(Vector2 direction) => new Vector2(-direction.y, direction.x);

        private void ResolveRope(BloomArena arena, bool hitStreetSolid)
        {
            Vector2 anchor = CurrentAnchor.Value;
            if (!RopePathClear(arena, Position, anchor, ignoreRoofs: true))
            {
                ReleaseRope(true);
                return;
            }

            Vector2 radial = Position - anchor;
            float distance = radial.magnitude;
            if (distance < .0001f)
                return;
            if (hitStreetSolid && distance > ropeLength + .018f)
            {
                // Let the winch keep its last legal length while the wall blocks shortening.
                ropeLength = distance;
                winchSpeed = 0f;
            }
            if (distance > ropeLength + .40f)
            {
                ReleaseRope(true);
                return;
            }

            Vector2 direction = radial / distance;
            if (distance >= ropeLength - .018f)
            {
                // Remove separation relative to the winch, including the radial pull while it reels.
                float away = Vector2.Dot(Velocity, direction) - winchSpeed;
                if (away > 0f)
                    Velocity -= direction * away;
            }
        }

        private bool MoveOnStreet(BloomArena arena, Vector2 motion)
        {
            Vector2 next = arena.Street.Move(Position, motion, Radius, ignoreRoofs: StreetAirborne);
            Vector2 travel = next - Position;
            Vector2 blocked = motion - travel;
            Position = next;
            if (blocked.sqrMagnitude <= StreetMovementTolerance * StreetMovementTolerance)
                return false;

            Vector2 normal = blocked.normalized;
            float inward = Vector2.Dot(Velocity, normal);
            if (inward > 0f) Velocity -= normal * inward;
            dashTime = dashMomentum = 0f;
            if (Velocity.sqrMagnitude < SwingTravelSpeed * SwingTravelSpeed || Vector2.Dot(Velocity, travel) <= 0f)
                swingMomentum = 0f;
            return true;
        }

        private Vector2 MoveThroughDividers(BloomArena arena, Vector2 motion)
        {
            Vector2 point = Position;
            // Sweep the remaining motion again to avoid skipping a lip after a rebound.
            for (int contact = 0; contact < 3 && motion.sqrMagnitude > 1e-10f; contact++)
            {
                float time = 1f;
                Vector2 normal = Vector2.zero;
                foreach (BloomDivider divider in arena.Dividers)
                {
                    if (Mathf.Abs(point.x - divider.X) > DividerRadius + Mathf.Abs(motion.x) + DividerSkin)
                        continue;
                    FindDividerHit(divider, point, motion, ref time, ref normal);
                }

                if (normal == Vector2.zero)
                    return point + motion;

                point += time * motion + DividerSkin * normal;
                Velocity = ReflectInward(Velocity, normal);
                motion = (1f - time) * ReflectInward(motion, normal);
                dashTime = swingMomentum = 0f;
            }
            return point;
        }

        private static void FindDividerHit(BloomDivider divider, Vector2 point, Vector2 motion,
            ref float time, ref Vector2 normal)
        {
            if (Mathf.Abs(motion.x) > 1e-6f)
            {
                float side = -Mathf.Sign(motion.x);
                float faceX = divider.X + side * DividerRadius;
                float fraction = Mathf.Max(0f, (faceX - point.x) / motion.x);
                float contactY = point.y + fraction * motion.y;
                if ((point.x - faceX) * side >= -DividerSkin && fraction <= time &&
                    (contactY <= divider.GapLow || contactY >= divider.GapHigh))
                {
                    time = fraction;
                    normal = new Vector2(side, 0f);
                }
            }

            FindLipHit(new Vector2(divider.X, divider.GapLow), point, motion, ref time, ref normal);
            FindLipHit(new Vector2(divider.X, divider.GapHigh), point, motion, ref time, ref normal);
        }

        private static void FindLipHit(Vector2 tip, Vector2 point, Vector2 motion, ref float time, ref Vector2 normal)
        {
            Vector2 offset = point - tip;
            float approach = Vector2.Dot(offset, motion);
            if (approach >= 0f)
                return;
            float speed = motion.sqrMagnitude;
            float edgeDistance = offset.sqrMagnitude - DividerRadius * DividerRadius;
            float discriminant = approach * approach - speed * edgeDistance;
            if (discriminant <= 0f)
                return;

            float fraction = Mathf.Max(0f, (-approach - Mathf.Sqrt(discriminant)) / speed);
            if (fraction > time)
                return;

            time = fraction;
            normal = (offset + motion * fraction).normalized;
        }

        private static Vector2 ReflectInward(Vector2 value, Vector2 outward)
        {
            float inward = Mathf.Min(0f, Vector2.Dot(value, outward));
            return value - (1f + DividerRebound) * inward * outward;
        }

        private void ApplyBounds(BloomArena arena, Vector2 next)
        {
            float left = arena.Left + Radius;
            float right = arena.Right - Radius;
            float bottom = arena.Floor + Radius;
            float top = arena.Ceiling - Radius;
            Position = new Vector2(Mathf.Clamp(next.x, left, right), Mathf.Clamp(next.y, bottom, top));
            bool floorHit = next.y <= bottom && Velocity.y < 0f;
            if (next == Position && !floorHit)
                return;

            float vx = Velocity.x;
            float vy = Velocity.y;
            if (next.x < left)
                vx = Mathf.Max(3.4f, Mathf.Abs(vx) * .44f);
            else if (next.x > right)
                vx = -Mathf.Max(3.4f, Mathf.Abs(vx) * .44f);
            if (floorHit)
                vy = 0f;
            else if (next.y > top)
                vy = -Mathf.Max(3.8f, Mathf.Abs(vy) * .43f);

            Velocity = new Vector2(vx, vy);
            dashTime = swingMomentum = 0f;
        }

        internal void Present(float stepAlpha)
        {
            Vector2 center = Vector2.Lerp(PreviousPosition, Position, stepAlpha);
            model.position = center;
            float liftScale = StreetAirborne ? 1.13f : 1f;
            capsule.transform.localScale = new Vector3(capsuleScale.x * liftScale, capsuleScale.y * liftScale, capsuleScale.z);
            Color stateColor = SwingMomentumActive || DashStriking ? theme.Reward : theme.GetColor(BloomVisualKind.Player);
            capsule.color = Color.Lerp(stateColor, theme.Text, HurtFlash * .64f);

            bool showRope = Attached || RopeInFlight;
            rope.enabled = showRope;
            if (ropeTip.gameObject.activeSelf != showRope)
                ropeTip.gameObject.SetActive(showRope);
            if (showRope)
            {
                Vector2 end = CurrentAnchor ?? Vector2.Lerp(previousRopeTip, RopeTipPosition, stepAlpha);
                Vector2 offset = end - center;
                Vector2 start = center + Vector2.ClampMagnitude(offset, Radius);
                float charge = SwingCharge;
                rope.color = Color.Lerp(theme.GetColor(BloomVisualKind.Rope), theme.Reward, charge);
                BloomPaint.PlaceSegment(rope, start, end, Mathf.Lerp(.044f, .10f, charge));
                ropeTip.position = end;
                Vector2 direction = offset.sqrMagnitude > .00001f ? offset : shotDirection;
                ropeTip.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            }
        }

        internal void PresentWeapons(BloomItem? meleeEquipped, BloomItem? rangedEquipped,
            (Vector2 Direction, float Progress, bool Heavy) strike = default,
            (Vector2 Direction, float Recoil, float AimBlend, float Reload) shot = default,
            bool twoHandedGun = true)
        {
            heldHammer.enabled = meleeEquipped == BloomItem.Hammer;
            heldCrowbar.enabled = meleeEquipped == BloomItem.Crowbar;
            heldFireAxe.enabled = meleeEquipped == BloomItem.FireAxe;
            shotgun.Shape.enabled = rangedEquipped == BloomItem.Shotgun;
            pistol.Shape.enabled = rangedEquipped == BloomItem.Pistol;
            carbine.Shape.enabled = rangedEquipped == BloomItem.Carbine;
            bool hasMelee = meleeEquipped.HasValue;
            bool hasGun = rangedEquipped.HasValue;
            bool isCarbine = rangedEquipped == BloomItem.Carbine;
            bool firing = hasGun && shot.Recoil > 0f;
            nearGrip.enabled = hasMelee || hasGun;
            farGrip.enabled = meleeEquipped == BloomItem.FireAxe || hasGun && (hasMelee || twoHandedGun);
            RangedMuzzlePosition = null;
            if (shotgunMuzzle != null) shotgunMuzzle.enabled = firing && !isCarbine;
            if (carbineMuzzle != null) carbineMuzzle.enabled = firing && isCarbine;
            carbineCasing.enabled = firing && isCarbine;
            if (!hasMelee && !hasGun) return;

            // Vertical aiming keeps the last horizontal orientation to avoid flicker around the axis.
            if (Mathf.Abs(Aim.x) > .04f) weaponFacing = Mathf.Sign(Aim.x);
            Vector2 bodyCenter = capsule.transform.localPosition;
            Vector2 above = Perpendicular(Aim) * weaponFacing;
            if (meleeEquipped is BloomItem weapon)
            {
                Vector2 idle = hasGun ? (Aim + above * .59f).normalized : Aim;
                Vector2 direction = idle;
                float extension = 0f;
                float facing = weaponFacing;
                if (strike.Direction != Vector2.zero && strike.Progress < 1f)
                {
                    facing = FacingForWeapon(strike.Direction);
                    var (angle, reach, settle) = MeleeStroke(strike.Progress, weapon, strike.Heavy);
                    direction = TurnWeapon(strike.Direction, angle * facing);
                    direction = TurnWeapon(direction, Vector2.SignedAngle(direction, idle) * settle);
                    extension = reach;
                }
                Vector2 hand = bodyCenter + direction * (.59f + extension);
                if (hasGun) hand += above * .22f;
                (BloomShape shape, Vector3 scale) = weapon switch
                {
                    BloomItem.Crowbar => (heldCrowbar, crowbarScale),
                    BloomItem.FireAxe => (heldFireAxe, fireAxeScale),
                    _ => (heldHammer, hammerScale)
                };
                PoseWeapon(shape.transform, scale, hand, direction, 1f, facing);
                float gripOffset = weapon switch
                {
                    BloomItem.FireAxe => -.39f,
                    BloomItem.Crowbar => -.30f,
                    _ => -.28f
                };
                PoseGrip(nearGrip, nearGripScale, hand, direction, gripOffset, facing);
                if (weapon == BloomItem.FireAxe)
                    PoseGrip(farGrip, farGripScale, hand, direction, -.09f, facing, supporting: true);
            }
            if (rangedEquipped is BloomItem gun)
            {
                var (held, reachOffset, recoilDistance, gripOffset, barrelReach, flashScale) = gun switch
                {
                    BloomItem.Pistol => (pistol, -.17f, .22f, -.21f, .44f, .60f),
                    BloomItem.Carbine => (carbine, .07f, .33f, -.39f, .78f, 1.05f),
                    _ => (shotgun, 0f, .39f, -.35f, .70f, 1f)
                };
                float recoil = isCarbine ? shot.Recoil * shot.Recoil : Mathf.SmoothStep(0f, 1f, shot.Recoil);
                float reload = Mathf.Max(0f, Mathf.Sin(shot.Reload * Mathf.PI)) * (1f - recoil);
                float aimBlend = Mathf.SmoothStep(0f, 1f, shot.AimBlend);
                Vector2 heading = TurnWeapon(Aim, Vector2.SignedAngle(Aim, shot.Direction) * aimBlend);
                float facing = FacingForWeapon(heading);
                Vector2 side = Perpendicular(heading) * facing;
                float kick = isCarbine ? .41f : .29f;
                Vector2 direction = (heading + side * (kick * recoil - .72f * reload)).normalized;
                float gripReach = (hasMelee ? .96f : 1.05f) + reachOffset - recoilDistance * recoil - .24f * reload;
                float gripHeight = (hasMelee ? -.22f : 0f) + .11f * recoil - .17f * reload;
                Vector2 hand = bodyCenter + heading * gripReach + side * gripHeight;
                float size = hasMelee ? .90f : 1f;
                PoseWeapon(held.Shape.transform, held.Scale, hand, direction, size, facing);
                if (hasMelee)
                    PoseGrip(farGrip, farGripScale, hand, direction, gripOffset * size, facing, supporting: true);
                else
                {
                    PoseGrip(nearGrip, nearGripScale, hand, direction, gripOffset * size, facing);
                    if (twoHandedGun)
                        PoseGrip(farGrip, farGripScale, hand, direction, .20f - .16f * reload, facing, supporting: true);
                }
                Vector2 muzzle = held.BarrelTip is Vector2 tip
                    ? model.InverseTransformPoint(held.Shape.transform.TransformPoint(tip))
                    : hand + direction * (barrelReach * size) + Perpendicular(direction) * (.065f * size * facing);
                RangedMuzzlePosition = model.TransformPoint(muzzle);
                if (!firing) return;
                float progress = Mathf.Clamp01(1f - shot.Recoil);
                var flash = isCarbine ? carbineMuzzle : shotgunMuzzle;
                var frames = isCarbine ? carbineMuzzleFrames : shotgunMuzzleFrames;
                PresentMuzzle(flash, frames, muzzle, held.Shape.transform.localRotation, flashScale, progress);
                if (isCarbine) PresentCarbineCasing(hand, direction, side, facing, progress);
            }
        }

        private SpriteRenderer MakeMuzzle(BloomPaint paint, string name, Sprite[] frames)
        {
            if (frames is not { Length: > 0 }) return null;
            var flash = paint.Group(model, name).gameObject.AddComponent<SpriteRenderer>();
            flash.sortingOrder = 47;
            return flash;
        }

        private static void PresentMuzzle(SpriteRenderer flash, Sprite[] frames, Vector2 position,
            Quaternion rotation, float scale, float progress)
        {
            if (flash == null) return;
            int frame = Mathf.Min(frames.Length - 1, (int)(progress * frames.Length));
            flash.sprite = frames[frame];
            flash.transform.localPosition = position;
            flash.transform.localRotation = rotation;
            flash.transform.localScale = Vector3.one * scale;
        }

        private void PresentCarbineCasing(Vector2 receiver, Vector2 direction, Vector2 side, float facing, float progress)
        {
            float lift = .12f + .46f * progress - .14f * progress * progress;
            Vector2 center = receiver - direction * (.09f + .27f * progress) + side * lift;
            Vector2 half = TurnWeapon(direction, (38f + 215f * progress) * facing) * .08f;
            BloomPaint.PlaceSegment(carbineCasing, center - half, center + half, .06f);
            var color = new Color32(225, 158, 72, (byte)Mathf.RoundToInt(255f * (1f - Mathf.InverseLerp(.50f, 1f, progress))));
            carbineCasing.color = color;
        }

        private static void PoseGrip(BloomShape grip, Vector3 scale, Vector2 weaponCenter, Vector2 heading,
            float handleOffset, float facing, bool supporting = false)
        {
            float side = supporting ? -facing : facing;
            Vector2 position = weaponCenter + heading * handleOffset + Perpendicular(heading) * (.045f * side);
            PoseWeapon(grip.transform, scale, position, heading, 1f, side);
        }

        private static (float Angle, float Reach, float Settle) MeleeStroke(float progress, BloomItem weapon, bool heavy)
        {
            var (windupEnd, contact, followThroughEnd, startAngle, windupAngle, followThroughAngle,
                drawBack, contactReach, followThroughReach) = weapon switch
            {
                BloomItem.Crowbar => (.12f, .33f, .57f, -24f, -44f, 47f, -.08f, .33f, .32f),
                BloomItem.FireAxe => (.26f, .46f, .72f, -49f, -109f, 118f, -.20f, .38f, .44f),
                _ => heavy ? (.21f, .43f, .68f, -45f, -94f, 104f, -.16f, .32f, .39f) :
                    (.16f, .38f, .59f, -32f, -62f, 62f, -.09f, .22f, .25f)
            };

            if (progress < windupEnd)
            {
                float windup = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, windupEnd, progress));
                return (Mathf.Lerp(startAngle, windupAngle, windup), drawBack * windup, 0f);
            }
            if (progress < contact)
            {
                float swing = Mathf.InverseLerp(windupEnd, contact, progress);
                swing = Mathf.Lerp(swing, swing * swing, .64f);
                return (Mathf.Lerp(windupAngle, 0f, swing), Mathf.Lerp(drawBack, contactReach, swing), 0f);
            }
            if (progress < followThroughEnd)
            {
                float follow = Mathf.InverseLerp(contact, followThroughEnd, progress);
                follow = 1f - (1f - follow) * (1f - follow);
                return (followThroughAngle * follow, Mathf.Lerp(contactReach, followThroughReach, follow), 0f);
            }
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(followThroughEnd, 1f, progress));
            return (followThroughAngle, followThroughReach * (1f - settle), settle);
        }

        private float FacingForWeapon(Vector2 heading) => Mathf.Abs(heading.x) > .04f ? Mathf.Sign(heading.x) : weaponFacing;

        private static Vector2 TurnWeapon(Vector2 heading, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return heading * Mathf.Cos(angle) + Perpendicular(heading) * Mathf.Sin(angle);
        }

        private static void PoseWeapon(Transform weapon, Vector3 scale, Vector2 hand, Vector2 direction, float size,
            float facing)
        {
            weapon.localPosition = hand;
            weapon.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            // The sprites point along local +X. Reflecting Y keeps them upright when aimed left.
            weapon.localScale = new Vector3(scale.x * size, scale.y * size * facing, scale.z);
        }

    }
}
