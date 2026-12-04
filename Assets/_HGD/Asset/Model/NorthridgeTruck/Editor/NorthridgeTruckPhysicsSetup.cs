using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

internal static class NorthridgeTruckPhysicsSetup
{
    private const float WheelRadius = .447f;
    private const float WheelbaseMeters = 3.41f;
    private const float SuspensionTravel = .26f;

    // Hierarchy에서 FBX 인스턴스를 선택하여 별도 물리 루트를 생성한다.
    [MenuItem("Tools/Northridge Truck/Setup Selected Model")]
    private static void SetupSelected()
    {
        GameObject selected = Selection.activeGameObject;
        if (selected == null || EditorUtility.IsPersistent(selected)) { Debug.LogError("Select a truck model instance in the Hierarchy."); return; }
        if (selected.GetComponentInParent<NorthridgeTruckDrive>() != null) { Debug.LogError("Truck already configured."); return; }
        GameObject copy = UnityEngine.Object.Instantiate(selected);
        copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        try
        {
            GameObject vehicle = Create(copy);
            vehicle.transform.SetPositionAndRotation(selected.transform.position, selected.transform.rotation);
            Undo.RegisterCreatedObjectUndo(vehicle, "Setup Truck");
            Undo.RecordObject(selected, "Disable Original Truck");
            selected.SetActive(false);
            Selection.activeGameObject = vehicle;
        }
        catch (Exception e) { if (copy != null) UnityEngine.Object.DestroyImmediate(copy); Debug.LogException(e); }
    }

    public static GameObject Create(GameObject model)
    {
        var bones = model.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        Transform Find(string name) { if (!bones.TryGetValue(name, out Transform bone)) throw new InvalidOperationException("Missing truck bone: " + name); return bone; }
        string[] ids = { "FL", "FR", "RL", "RR" };
        var wheels = ids.Select(id => Find("Wheel_" + id)).ToArray();
        var steer = new[] { Find("Steer_FL"), Find("Steer_FR") };
        var doors = new[] { Find("Cab_Door_L"), Find("Cab_Door_R"), Find("Cargo_Door_L"), Find("Cargo_Door_R") };
        Transform steeringWheel = Find("Steering_Wheel");
        Transform gear = Find("Gear_Shift");
        Vector3 front = (wheels[0].position + wheels[1].position) * .5f;
        Vector3 rear = (wheels[2].position + wheels[3].position) * .5f;
        Vector3 forward = front - rear;
        Vector3 right = wheels[1].position - wheels[0].position;
        Vector3 up = Vector3.Cross(forward, right);
        if (forward.sqrMagnitude < 1e-7f || up.sqrMagnitude < 1e-7f) throw new InvalidOperationException("Invalid truck orientation.");
        var vehicle = new GameObject("Northridge_Truck");
        try
        {
            model.name = "Visual_Rig";
            model.transform.SetParent(vehicle.transform, true);
            model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)) * model.transform.rotation;
            float importedWheelbase = forward.magnitude;
            if (Mathf.Abs(importedWheelbase - WheelbaseMeters) > .015f) model.transform.localScale *= WheelbaseMeters / importedWheelbase;
            Vector3 axleMid = (wheels[0].position + wheels[1].position + wheels[2].position + wheels[3].position) * .25f;
            model.transform.position += new Vector3(-axleMid.x, WheelRadius - axleMid.y, 0f);
            if (wheels[0].position.x >= 0 || wheels[0].position.z <= wheels[2].position.z) throw new InvalidOperationException("Incorrect truck orientation.");
            Rigidbody body = vehicle.AddComponent<Rigidbody>();
            body.mass = 3400f;
            body.linearDamping = .075f;
            body.angularDamping = .55f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = 7f;
            Transform physics = new GameObject("Vehicle_Physics").transform;
            physics.SetParent(vehicle.transform, false);
            var bindings = new NorthridgeTruckDrive.Wheel[4];
            for (int i = 0; i < bindings.Length; i++)
            {
                bool frontWheel = i < 2;
                var node = new GameObject("WheelCollider_" + ids[i]);
                node.transform.SetParent(physics, false);
                node.transform.position = wheels[i].position + vehicle.transform.up * (SuspensionTravel * .5f);
                WheelCollider wheel = node.AddComponent<WheelCollider>();
                wheel.radius = WheelRadius;
                wheel.mass = 48f;
                wheel.suspensionDistance = SuspensionTravel;
                wheel.wheelDampingRate = .55f;
                wheel.forceAppPointDistance = .13f;
                JointSpring spring = wheel.suspensionSpring;
                spring.spring = frontWheel ? 68000f : 76000f;
                spring.damper = frontWheel ? 7200f : 7800f;
                spring.targetPosition = .5f;
                wheel.suspensionSpring = spring;
                WheelFrictionCurve longitudinal = wheel.forwardFriction;
                longitudinal.stiffness = 1.1f;
                wheel.forwardFriction = longitudinal;
                WheelFrictionCurve lateral = wheel.sidewaysFriction;
                lateral.stiffness = frontWheel ? 1.06f : 1.13f;
                wheel.sidewaysFriction = lateral;
                bindings[i] = new NorthridgeTruckDrive.Wheel { collider = wheel, visual = wheels[i], steeringBone = frontWheel ? steer[i] : null, steer = frontWheel, driven = !frontWheel };
            }
            Box(physics, "Chassis_Collider", new Vector3(0, .66f, -.06f), new Vector3(1.39f, .45f, 5.78f));
            Box(physics, "Cab_Collider", new Vector3(0, 1.53f, 2.15f), new Vector3(1.82f, 1.89f, 1.8f));
            Box(physics, "Cargo_Floor_Collider", new Vector3(0, .98f, -.87f), new Vector3(2.23f, .13f, 4.20f));
            Box(physics, "Cargo_Roof_Collider", new Vector3(0, 3.12f, -.87f), new Vector3(2.23f, .11f, 4.20f));
            Box(physics, "Cargo_Left_Collider", new Vector3(-1.10f, 2.06f, -.87f), new Vector3(.07f, 2.06f, 4.20f));
            Box(physics, "Cargo_Right_Collider", new Vector3(1.10f, 2.06f, -.87f), new Vector3(.07f, 2.06f, 4.20f));
            Box(physics, "Cargo_Bulkhead_Collider", new Vector3(0, 2.06f, 1.20f), new Vector3(2.1f, 2.06f, .09f));
            body.centerOfMass = new Vector3(0, .86f, -.18f);
            var driver = vehicle.AddComponent<NorthridgeTruckDrive>();
            driver.Bind(bindings, doors, steeringWheel, gear);
            return vehicle;
        }
        catch { UnityEngine.Object.DestroyImmediate(vehicle); throw; }
    }

    private static void Box(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = center;
        obj.AddComponent<BoxCollider>().size = size;
    }
}
