using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class NorthridgeTruckDrive : MonoBehaviour
{
    public enum DoorId { CabLeft, CabRight, CargoLeft, CargoRight }

    [Serializable]
    public sealed class Wheel
    {
        public WheelCollider collider;
        public Transform visual;
        public Transform steeringBone;
        public bool steer;
        public bool driven;

        internal Quaternion visualOffset;
        internal Quaternion steeringRest;
        internal Vector3 steeringAxisLocal;
    }

    [SerializeField] private Wheel[] wheels = Array.Empty<Wheel>();
    [SerializeField] private Transform[] doorBones = Array.Empty<Transform>();
    [SerializeField] private Transform steeringWheel;
    [SerializeField] private Transform gearShift;

    [Header("Input")]
    [SerializeField] private bool keyboardInput = true;

    [Header("Drive")]
    [SerializeField, Min(0)] private float totalDriveTorque = 2600f;
    [SerializeField, Min(0)] private float serviceBrakeTorque = 3200f;
    [SerializeField, Min(0)] private float parkingBrakeTorque = 4500f;
    [SerializeField, Min(0.1f)] private float forwardLimitKmh = 75f;
    [SerializeField, Min(0.1f)] private float reverseLimitKmh = 18f;
    [SerializeField, Range(0, 35)] private float lowSpeedSteering = 33f;
    [SerializeField, Range(0, 35)] private float highSpeedSteering = 10f;
    [SerializeField, Min(1)] private float steerDegreesPerSecond = 135f;

    [Header("Doors")]
    [SerializeField, Min(1)] private float doorDegreesPerSecond = 115f;
    [SerializeField, Min(0)] private float doorSpeedLimitKmh = 2f;

    private static readonly float[] DoorOpenAngles = { 72f, -72f, 106f, -106f };
    private readonly bool[] doorRequested = new bool[4];
    private readonly float[] doorAngle = new float[4];
    private readonly Quaternion[] doorRest = new Quaternion[4];
    private readonly Vector3[] doorAxisLocal = new Vector3[4];
    private Rigidbody body;
    private Quaternion steeringWheelRest;
    private Quaternion gearRest;
    private Vector3 steeringWheelAxisLocal;
    private Vector3 gearAxisLocal;
    private float forwardCommand, steeringCommand, brakeCommand, steerAngle, gearAngle;
    private float drivenCount;
    private bool handbrake;
    private bool ready;

    public float SpeedKmh => body == null ? 0f : body.linearVelocity.magnitude * 3.6f;
    public bool KeyboardInput { get => keyboardInput; set => keyboardInput = value; }

    // Called by the prefab builder. The scene uses serialized references.
    public void Bind(Wheel[] wheelBindings, Transform[] doors, Transform steering, Transform gear)
    {
        wheels = wheelBindings;
        doorBones = doors;
        steeringWheel = steering;
        gearShift = gear;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        if (wheels.Length != 4 || doorBones.Length != 4)
        {
            Debug.LogError("Northridge Truck requires four wheel and four door bindings.", this);
            enabled = false;
            return;
        }
        foreach (Wheel wheel in wheels)
        {
            if (wheel == null || wheel.collider == null || wheel.visual == null)
            {
                Debug.LogError("Northridge Truck is missing a wheel collider or a wheel bone.", this);
                enabled = false;
                return;
            }
            wheel.visualOffset = Quaternion.Inverse(wheel.collider.transform.rotation) * wheel.visual.rotation;
            if (wheel.steeringBone != null)
            {
                wheel.steeringRest = wheel.steeringBone.localRotation;
                wheel.steeringAxisLocal = wheel.steeringBone.InverseTransformDirection(transform.up);
            }
            if (wheel.driven) drivenCount++;
        }
        for (int i = 0; i < doorBones.Length; i++)
        {
            if (doorBones[i] == null)
            {
                Debug.LogError("Northridge Truck is missing a door hinge bone.", this);
                enabled = false;
                return;
            }
            doorRest[i] = doorBones[i].localRotation;
            doorAxisLocal[i] = doorBones[i].InverseTransformDirection(transform.up);
        }
        if (steeringWheel != null)
        {
            steeringWheelRest = steeringWheel.localRotation;
            Vector3 column = (-transform.forward * .82f + transform.up * .57f).normalized;
            steeringWheelAxisLocal = steeringWheel.InverseTransformDirection(column);
        }
        if (gearShift != null)
        {
            gearRest = gearShift.localRotation;
            gearAxisLocal = gearShift.InverseTransformDirection(transform.right);
        }
        if (drivenCount == 0)
        {
            Debug.LogError("Northridge Truck requires at least one driven wheel.", this);
            enabled = false;
            return;
        }
        wheels[0].collider.ConfigureVehicleSubsteps(5f, 12, 6);
        ready = true;
    }

    public void SetDriveInput(float forward, float steer, float brake, bool parkingBrake)
    {
        forwardCommand = Mathf.Clamp(forward, -1f, 1f);
        steeringCommand = Mathf.Clamp(steer, -1f, 1f);
        brakeCommand = Mathf.Clamp01(brake);
        handbrake = parkingBrake;
    }

    public bool SetDoorOpen(DoorId id, bool open)
    {
        int i = (int)id;
        if ((uint)i >= doorRequested.Length || (open && SpeedKmh > doorSpeedLimitKmh))
            return false;
        doorRequested[i] = open;
        return true;
    }

    private void ToggleDoor(DoorId id) => SetDoorOpen(id, !doorRequested[(int)id]);

    private void Update()
    {
        if (!keyboardInput)
            return;
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k == null)
        {
            SetDriveInput(0, 0, 0, false);
            return;
        }
        float forward = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1 : 0) -
                        (k.sKey.isPressed || k.downArrowKey.isPressed ? 1 : 0);
        float turn = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1 : 0) -
                     (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1 : 0);
        SetDriveInput(forward, turn, 0, k.spaceKey.isPressed);
        if (k.digit1Key.wasPressedThisFrame) ToggleDoor(DoorId.CabLeft);
        if (k.digit2Key.wasPressedThisFrame) ToggleDoor(DoorId.CabRight);
        if (k.digit3Key.wasPressedThisFrame) ToggleDoor(DoorId.CargoLeft);
        if (k.digit4Key.wasPressedThisFrame) ToggleDoor(DoorId.CargoRight);
#elif ENABLE_LEGACY_INPUT_MANAGER
        float forward = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) -
                        (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
        float turn = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) -
                     (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
        SetDriveInput(forward, turn, 0, Input.GetKey(KeyCode.Space));
        if (Input.GetKeyDown(KeyCode.Alpha1)) ToggleDoor(DoorId.CabLeft);
        if (Input.GetKeyDown(KeyCode.Alpha2)) ToggleDoor(DoorId.CabRight);
        if (Input.GetKeyDown(KeyCode.Alpha3)) ToggleDoor(DoorId.CargoLeft);
        if (Input.GetKeyDown(KeyCode.Alpha4)) ToggleDoor(DoorId.CargoRight);
#endif
    }

    private void FixedUpdate()
    {
        if (!ready)
            return;
        float speed = Vector3.Dot(body.linearVelocity, transform.forward);
        float limit = (forwardCommand < 0 ? reverseLimitKmh : forwardLimitKmh) / 3.6f;
        bool changeDirection = Mathf.Abs(speed) > .45f && Mathf.Abs(forwardCommand) > .01f &&
                               Mathf.Sign(forwardCommand) != Mathf.Sign(speed);
        float service = changeDirection ? Mathf.Max(Mathf.Abs(forwardCommand), brakeCommand) : brakeCommand;
        float drive = 0f;
        if (!handbrake && service < .01f)
        {
            float speedFactor = Mathf.Clamp01((limit - Mathf.Abs(speed)) / 2.2f);
            drive = forwardCommand * totalDriveTorque * speedFactor / drivenCount;
        }
        if (Mathf.Abs(forwardCommand) < .01f && Mathf.Abs(speed) < .35f && body.linearVelocity.sqrMagnitude < .3f)
            service = Mathf.Max(service, .12f);

        float steeringFraction = Mathf.InverseLerp(3f, forwardLimitKmh, Mathf.Abs(speed) * 3.6f);
        float angleLimit = Mathf.Lerp(lowSpeedSteering, highSpeedSteering, steeringFraction);
        steerAngle = Mathf.MoveTowards(steerAngle, steeringCommand * angleLimit,
                                      steerDegreesPerSecond * Time.fixedDeltaTime);
        foreach (Wheel wheel in wheels)
        {
            WheelCollider wc = wheel.collider;
            wc.steerAngle = wheel.steer ? steerAngle : 0f;
            wc.motorTorque = wheel.driven ? drive : 0f;
            wc.brakeTorque = handbrake && wheel.driven
                ? Mathf.Max(parkingBrakeTorque, service * serviceBrakeTorque)
                : service * serviceBrakeTorque;
        }

        // Close doors as the vehicle starts moving. Door bones do not control vehicle collision.
        if (SpeedKmh > doorSpeedLimitKmh)
            Array.Clear(doorRequested, 0, doorRequested.Length);
    }

    private void LateUpdate()
    {
        if (!ready)
            return;
        foreach (Wheel wheel in wheels)
        {
            wheel.collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
            if (wheel.steeringBone != null)
            {
                wheel.steeringBone.localRotation = wheel.steeringRest *
                    Quaternion.AngleAxis(steerAngle, wheel.steeringAxisLocal);
                wheel.steeringBone.position = position;
            }
            wheel.visual.SetPositionAndRotation(position, rotation * wheel.visualOffset);
        }
        for (int i = 0; i < doorBones.Length; i++)
        {
            float target = doorRequested[i] ? DoorOpenAngles[i] : 0f;
            doorAngle[i] = Mathf.MoveTowards(doorAngle[i], target, doorDegreesPerSecond * Time.deltaTime);
            doorBones[i].localRotation = doorRest[i] * Quaternion.AngleAxis(doorAngle[i], doorAxisLocal[i]);
        }
        if (steeringWheel != null)
            steeringWheel.localRotation = steeringWheelRest *
                Quaternion.AngleAxis(steerAngle * 4f, steeringWheelAxisLocal);
        if (gearShift != null)
        {
            float position = forwardCommand > .05f ? 13f : forwardCommand < -.05f ? -12f : 0f;
            gearAngle = Mathf.MoveTowards(gearAngle, position, 64f * Time.deltaTime);
            gearShift.localRotation = gearRest * Quaternion.AngleAxis(gearAngle, gearAxisLocal);
        }
    }

    private void OnDisable()
    {
        if (!ready)
            return;
        foreach (Wheel wheel in wheels)
        {
            wheel.collider.motorTorque = 0f;
            wheel.collider.brakeTorque = serviceBrakeTorque;
            wheel.collider.steerAngle = 0f;
        }
    }
}
