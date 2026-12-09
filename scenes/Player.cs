using Godot;

namespace Odainsaker.scenes;

public partial class Player : CharacterBody3D
{
	// m/s
	[Export]
	float _walkSpeed = 3.5f;
	
	// How high the player walks up without jumping: one block (VoxelWorld.BlockSize = 0.5) plus a bit.
	[Export]
	float _stepHeight = 0.55f;

	// m/s while "sprint" is held.
	[Export]
	float _runSpeed = 7f;

	[Export]
	float _acceleration = 10f;

	[Export]
	float _airAcceleration = 5f;

	// m/s² (before it was taken off once per physics frame, so it depended on the frame rate).
	[Export]
	float _gravity = 20f;

	[Export]
	float _maxTerminalVelocity = 54f;

	// m/s: 7 jumps about 1.2 m high, a bit more than two blocks.
	[Export]
	private float _jumpPower = 7f;

	// How fast the model turns towards the walking direction.
	[Export]
	float _turnSpeed = 12f;

	[Export(PropertyHint.Range, "0.1,1.0")]
	float _mouseSensitivity = 0.3f;

	[Export(PropertyHint.Range, "-90,0,1")]
	private float _minPitch = -90f;

	[Export(PropertyHint.Range, "0,90,1.0")]
	float _maxPitch = 90f;

	
	private Vector3 _pivotRest;
	
	private const float JumpTakeOffTime = 0.18f;
	private const float JumpLandTime = 0.63f;
	private float _yVelocity;
	private float _airTime;
	private float _modelYaw;
	private Camera3D _camera;
	private SpringArm3D _cameraBoom;
	private Node3D _cameraPivot;
	private Node3D _model;
	private AnimationPlayer _animation;

	public override void _Ready()
	{
		_cameraPivot = GetNode<Node3D>("CameraPivot");
		_cameraBoom = GetNode<SpringArm3D>("CameraPivot/CameraBoom");
		_pivotRest = _cameraPivot.Position;
		
		_camera = GetNode<Camera3D>("CameraPivot/CameraBoom/Camera3D");
		_model = GetNode<Node3D>("Model");
		_animation = _model.GetNode<AnimationPlayer>("AnimationPlayer");

		// glTF has no loop flag: these clips loop, the others (Jump, Attack, ...) play once.
		foreach (string clip in new[] { "Idle", "Walk", "Run" })
			_animation.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;

		
		var jump = _animation.GetAnimation("Jump");
		for (var i = jump.GetTrackCount() - 1; i >= 0; i--)
		{
			if (jump.TrackGetType(i) == Animation.TrackType.Position3D && jump.TrackGetPath(i).ToString().EndsWith(":Root"))
				jump.RemoveTrack(i);
		}
		
		_modelYaw = _model.GlobalRotation.Y;
		_animation.Play("Idle");

		Input.SetMouseMode(Input.MouseModeEnum.Captured);
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);
		
		
		if (@event.IsActionPressed("scroll_up")) {
			_cameraBoom.SpringLength = Mathf.Min(_cameraBoom.SpringLength+0.1f, 6);
		}
		if (@event.IsActionPressed("scroll_down")) {
			_cameraBoom.SpringLength = Mathf.Max(_cameraBoom.SpringLength-0.1f, 1);
		}

		if (@event.IsActionPressed("ui_cancel"))
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			return;
		}

		if (@event is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
		{
			Input.MouseMode = Input.MouseModeEnum.Captured;
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event is InputEventMouseMotion mouseMotion && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			Vector3 rotDeg = RotationDegrees;
			rotDeg.Y -= mouseMotion.Relative.X * _mouseSensitivity;
			RotationDegrees = rotDeg;

			rotDeg = _cameraPivot.RotationDegrees;
			rotDeg.X -= mouseMotion.Relative.Y * _mouseSensitivity;
			rotDeg.X = Mathf.Clamp(rotDeg.X, _minPitch, _maxPitch);
			_cameraPivot.RotationDegrees = rotDeg;
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		base._PhysicsProcess(delta);
		float dt = (float)delta;
		Vector3 direction = HandleMovement(dt);
		_cameraPivot.Position = _cameraPivot.Position.Lerp(_pivotRest, 12f * dt);
		UpdateModel(dt, direction);
	}

	// Moves the body and returns the walking direction (zero when standing).
	private Vector3 HandleMovement(float delta)
	{
		Vector2 input = Input.GetVector("left", "right", "forward", "backward");
		Vector3 direction = (Transform.Basis * new Vector3(input.X, 0f, input.Y)).Normalized();
		float speed = Input.IsActionPressed("sprint") ? _runSpeed : _walkSpeed;

		float accel = IsOnFloor() ? _acceleration : _airAcceleration;
		Vector3 horizontal = new Vector3(Velocity.X, 0f, Velocity.Z).Lerp(direction * speed, accel * delta);

		if (IsOnFloor())
			_yVelocity = -0.1f;
		else
			_yVelocity = Mathf.Clamp(_yVelocity - _gravity * delta, -_maxTerminalVelocity, _maxTerminalVelocity);

		if (IsOnCeiling() && _yVelocity > 0f)
			_yVelocity = 0f;

		if (Input.IsActionPressed("jump") && IsOnFloor())
		{
			_yVelocity = _jumpPower;
			_airTime = 1f; // show the jump at once, not only after a moment in the air
		}

		float stepped = TryStepUp(horizontal, delta);
		
		if (stepped > 0f)
			_cameraPivot.Position -= Vector3.Up * stepped;
		
		Velocity = new Vector3(horizontal.X, _yVelocity, horizontal.Z);
		MoveAndSlide();
		return direction;
	}
	
	// Walking against a step up to _stepHeight high: puts the body on top of it. Returns how far it went up.
	private float TryStepUp(Vector3 horizontal, float delta)
	{
		if (!IsOnFloor() || horizontal.LengthSquared() < 0.01f)
			return 0f;

		// Look at least 10 cm ahead, so slow walking finds the step too.
		Vector3 forward = horizontal.Normalized() * Mathf.Max(horizontal.Length() * delta, 0.1f);
		Transform3D start = GlobalTransform;

		if (!TestMove(start, forward))                        // nothing in the way
			return 0f;
		Vector3 up = Vector3.Up * _stepHeight;
		if (TestMove(start, up))                              // no room above the head
			return 0f;
		Transform3D raised = start.Translated(up);
		if (TestMove(raised, forward))                        // still blocked up there: a wall, not a step
			return 0f;

		// Go down again onto the top of the step.
		Transform3D ahead = raised.Translated(forward);
		var hit = new KinematicCollision3D();
		if (!TestMove(ahead, Vector3.Down * _stepHeight, hit))
			return 0f;                                        // nothing to stand on (edge of a hole)

		Vector3 newPosition = ahead.Origin + hit.GetTravel();
		float stepped = newPosition.Y - GlobalPosition.Y;
		GlobalPosition = newPosition;
		return stepped;
	}

	// Turns the model towards the walking direction and picks the animation from the speed.
	private void UpdateModel(float delta, Vector3 direction)
	{
		if (direction != Vector3.Zero)
			_modelYaw = Mathf.LerpAngle(_modelYaw, Mathf.Atan2(direction.X, direction.Z), _turnSpeed * delta);
		_model.GlobalRotation = new Vector3(0f, _modelYaw, 0f);
		
		_airTime = IsOnFloor() ? 0f : _airTime + delta;

		var flatSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
		string clip;
		if (_airTime > 0.2f)
			clip = "Jump";
		else if (flatSpeed < 0.3f)
			clip = "Idle";
		else if (flatSpeed < (_walkSpeed + _runSpeed) * 0.5f)
			clip = "Walk";
		else
			clip = "Run";
		
		if (_animation.AssignedAnimation == clip)
			return;

		if (clip == "Jump")
		{
			var flightTime = 2f * _jumpPower / _gravity;
			_animation.Play("Jump", 0.05, (JumpLandTime - JumpTakeOffTime) / flightTime);
			_animation.Seek(JumpTakeOffTime, true);
		}
		else
		{
			_animation.Play(clip, 0.15);
		}
	}
}
