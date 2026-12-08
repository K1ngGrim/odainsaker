using Godot;

namespace Odainsaker.scenes;

public partial class Player : CharacterBody3D
{
	[Export]
	float _speed = 20f;
	
	[Export]
	float _acceleration = 10f;
	
	[Export]
	float _airAcceleration = 5f;
	
	[Export]
	float _gravity = 0.98f;
	
	[Export]
	float _maxTerminalVelocity = 54f;

	[Export] 
	private float _jumpPower = 20f;
	
	[Export(PropertyHint.Range, "0.1,1.0")]
	float _mouseSensitivity = 0.3f;

	[Export(PropertyHint.Range, "-90,0,1")]
	private float _minPitch = -90f;
	
	[Export(PropertyHint.Range, "0,90,1.0")]
	float _maxPitch = 90f;
	
	private float _yVelocity;
	private Camera3D _camera;
	private Node3D _cameraPivot;

	public override void _Ready()
	{
		_cameraPivot = GetNode<Node3D>("CameraPivot");
		_camera = GetNode<Camera3D>("CameraPivot/CameraBoom/Camera3D");
		
		Input.SetMouseMode(Input.MouseModeEnum.Captured);
	}

	public override void _Process(double delta)
	{
		if (Input.IsActionJustPressed("ui_cancel"))
		{
			Input.SetMouseMode(Input.MouseModeEnum.Visible);
		}
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);
		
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
		HandleMovement((float)delta);
	}

	private void HandleMovement(float delta)
	{
		Vector3 direction = new Vector3();

		if (Input.IsActionPressed("forward"))
		{
			direction -= Transform.Basis.Z;
		}
		if (Input.IsActionPressed("backward"))
		{
			direction += Transform.Basis.Z;
		}
		if (Input.IsActionPressed("left"))
		{
			direction -= Transform.Basis.X;
		}
		if (Input.IsActionPressed("right"))
		{
			direction += Transform.Basis.X;
		}
		
		direction = direction.Normalized();
		
		float accel = IsOnFloor() ? _acceleration : _airAcceleration;
		this.Velocity = Velocity.Lerp(direction * _speed, accel * (float)delta);

		if (IsOnFloor()) {
			_yVelocity = -0.01f;
		}
		else
		{
			_yVelocity = Mathf.Clamp(_yVelocity - _gravity, -_maxTerminalVelocity, _maxTerminalVelocity);
		}

		if (Input.IsActionPressed("jump") && IsOnFloor())
			_yVelocity = _jumpPower;
		
		Velocity = new Vector3(Velocity.X, _yVelocity, Velocity.Z);
		MoveAndSlide();
	}
}
