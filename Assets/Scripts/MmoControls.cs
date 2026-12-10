using ITKamianets.Engine.Character;
using ITKamianets.Engine.CharacterView;
using ITKamianets.Engine.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Temnorid.Craft
{
	/// <summary>
	/// Keyboard and mouse controls in the style of classic online RPGs, for the local worker.
	///
	/// - The cursor is hidden while no panel is open. Hold Left Alt to show it and click the bars at the edges of the screen.
	/// - W and S walk forward and back, A and D step sideways, Q and E turn the worker. R is the action key (gather, store).
	/// - Hold the right button: the mouse turns the camera and the worker with it; Q and E then step sideways too.
	/// - Hold the left button: the mouse turns only the camera, to look around while the worker keeps going its own way.
	/// - Both buttons: run forward. Middle button: run forward until pressed again (or until W or S).
	/// - The wheel zooms the camera in and out.
	///
	/// With a gamepad, a touch screen or a headset it steps aside and <see cref="CharacterViewControls"/> drives the worker as before.
	/// Runs after the camera reads its own look (it is told not to) and before the motor steps.
	/// </summary>
	[RequireComponent(typeof(CharacterMotor))]
	[DefaultExecutionOrder(-45)]
	public sealed class MmoControls : MonoBehaviour
	{
		const string MapName = "Craft";

		[Tooltip("How fast Q and E turn the worker without the right button, in degrees per second.")]
		public float KeyTurnSpeed = 180f;

		[Tooltip("How fast the camera swings back behind the walking worker after looking around, in degrees per second.")]
		public float FollowSpeed = 240f;

		[Tooltip("Multiplies the mouse look from 3d-unity-input while a button is held.")]
		public float Sensitivity = 1f;

		[Tooltip("Camera distance per wheel step, in metres, and the closest it gets before first person.")]
		public float ZoomStep = 0.75f;
		public float MinDistance = 1.5f;

		[Tooltip("The farthest the wheel zooms out, in metres. Zero keeps the camera's normal distance as the limit.")]
		public float MaxDistance;

		/// <summary>True while these controls drive the worker (keyboard and mouse, no headset).</summary>
		public bool Active { get; private set; }

		/// <summary>Running forward on its own after a middle click.</summary>
		public bool AutoRun { get; private set; }

		CharacterMotor _motor;
		CharacterViewControls _defaultControls;
		CharacterViewCamera _view;
		InputAction _autoRun;
		InputAction _showCursor;
		InputAction _turn;
		float _yaw;
		bool _orbit;
		bool _steer;
		bool _wasLeft;
		bool _wasRight;

		void Awake()
		{
			_motor = GetComponent<CharacterMotor>();
			_defaultControls = GetComponent<CharacterViewControls>();
			_yaw = transform.eulerAngles.y;
		}

		void Start()
		{
			var input = EngineInput.Default;
			var map = input.Asset.FindActionMap(MapName) ?? input.AddMap(MapName, m =>
			{
				var autoRun = m.AddAction("AutoRun", InputActionType.Button);
				autoRun.AddBinding("<Mouse>/middleButton", groups: EngineInputActions.Groups.KeyboardMouse);
				autoRun.AddBinding("<Keyboard>/numLock", groups: EngineInputActions.Groups.KeyboardMouse);
				var showCursor = m.AddAction("ShowCursor", InputActionType.Button);
				showCursor.AddBinding("<Keyboard>/leftAlt", groups: EngineInputActions.Groups.KeyboardMouse);
				var turn = m.AddAction("Turn", InputActionType.Value);
				turn.AddCompositeBinding("1DAxis")
					.With("Negative", "<Keyboard>/q", EngineInputActions.Groups.KeyboardMouse)
					.With("Positive", "<Keyboard>/e", EngineInputActions.Groups.KeyboardMouse);
			});
			_autoRun = map.FindAction("AutoRun");
			_showCursor = map.FindAction("ShowCursor");
			_turn = map.FindAction("Turn");
			UseRForActions(input);
		}

		void OnDisable() => SetActive(false);

		void Update()
		{
			if (_view == null && Camera.main != null)
			{
				_view = Camera.main.GetComponent<CharacterViewCamera>();
				if (_view != null && MaxDistance <= 0f) MaxDistance = _view.Settings.Distance;
			}
			var input = EngineInput.Default;
			SetActive(_view != null && !_view.XRActive && input.Scheme == InputScheme.KeyboardMouse);
			if (!Active) return;

			if (!input.PlayerEnabled)
			{
				// A menu is open: stand still, free the cursor, forget held buttons.
				AutoRun = false;
				_orbit = _steer = _wasLeft = _wasRight = false;
				SetCursorLocked(false);
				_motor.SetCommand(new CharacterCommand { Yaw = _yaw });
				return;
			}

			var actions = input.Player;
			var left = actions.Primary.IsPressed();
			var right = actions.Secondary.IsPressed();
			var overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

			// A drag starts only on a press over the world, not over a button of the screen.
			if (left && !_wasLeft) _orbit = !overUi || _steer;
			if (right && !_wasRight) _steer = !overUi || _orbit;
			if (!left) _orbit = false;
			if (!right) _steer = false;
			_wasLeft = left;
			_wasRight = right;

			// No panel open: the cursor stays hidden, unless Alt is held to click the bars at the edges of the screen.
			var dragging = _orbit || _steer;
			var wantsCursor = _showCursor != null && _showCursor.IsPressed();
			SetCursorLocked(dragging || !wantsCursor);

			// Mouse look while a button is held: the camera always, the worker too with the right button.
			var yaw = _view.Yaw;
			var pitch = _view.Pitch;
			if (dragging)
			{
				var look = input.ReadLookDegrees() * Sensitivity;
				yaw += look.x;
				pitch -= look.y;
			}

			var stick = Vector2.ClampMagnitude(actions.Move.ReadValue<Vector2>(), 1f);
			if (_autoRun != null && _autoRun.WasPressedThisFrame()) AutoRun = !AutoRun;
			if (Mathf.Abs(stick.y) > 0.1f) AutoRun = false;

			var forward = stick.y;
			if (AutoRun || (_orbit && _steer)) forward = 1f;

			// A and D always step sideways; Q and E turn, or step sideways too while the right button steers.
			var strafe = stick.x;
			var turnKeys = _turn != null ? _turn.ReadValue<float>() : 0f;
			if (_steer)
			{
				_yaw = yaw;
				strafe = Mathf.Clamp(strafe + turnKeys, -1f, 1f);
			}
			else
			{
				var turn = turnKeys * KeyTurnSpeed * Time.deltaTime;
				_yaw = Mathf.Repeat(_yaw + turn, 360f);
				if (!_orbit)
				{
					// The camera turns with the worker, and swings back behind it while it walks.
					yaw += turn;
					if (Mathf.Abs(forward) > 0.01f) yaw = Mathf.MoveTowardsAngle(yaw, _yaw, FollowSpeed * Time.deltaTime);
				}
			}

			_view.SetLook(yaw, pitch);
			Zoom(input, overUi);

			var facing = Quaternion.Euler(0f, _yaw, 0f);
			var move = Vector3.ClampMagnitude(facing * new Vector3(strafe, 0f, forward), 1f);
			_motor.SetCommand(new CharacterCommand
			{
				Move = move,
				Yaw = _yaw,
				Sprint = actions.Sprint.IsPressed() && forward > 0.5f,
				Jump = actions.Jump.WasPressedThisFrame(),
				Crouch = actions.Crouch.IsPressed(),
			});
		}

		/// <summary>E turns in Craft, so the action key (the engine's Interact, E by default) moves to R on the keyboard.</summary>
		static void UseRForActions(EngineInput input)
		{
			var interact = input.Player.Interact;
			for (var i = 0; i < interact.bindings.Count; i++)
				if (interact.bindings[i].path == "<Keyboard>/e") interact.ApplyBindingOverride(i, "<Keyboard>/r");
		}

		void Zoom(EngineInput input, bool overUi)
		{
			var scroll = input.UI.ScrollWheel.ReadValue<Vector2>().y;
			if (overUi || Mathf.Abs(scroll) < 0.01f) return;

			var settings = _view.Settings;
			if (scroll < 0f && _view.View == CameraView.FirstPerson)
			{
				_view.SetView(CameraView.ThirdPerson);
				settings.Distance = MinDistance;
				return;
			}

			var distance = settings.Distance - Mathf.Sign(scroll) * ZoomStep;
			if (distance < MinDistance && settings.AllowToggle)
			{
				_view.SetView(CameraView.FirstPerson);
				return;
			}
			settings.Distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
		}

		void SetActive(bool active)
		{
			if (active == Active) return;
			Active = active;

			if (_defaultControls != null) _defaultControls.enabled = !active;
			if (_view != null)
			{
				_view.LookEnabled = !active;
				_view.Settings.LockCursor = !active;
			}

			if (active) _yaw = _motor.Yaw;
			else
			{
				AutoRun = false;
				_orbit = _steer = false;
				SetCursorLocked(false);
			}
		}

		static void SetCursorLocked(bool locked)
		{
			Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
			Cursor.visible = !locked;
		}
	}

}
