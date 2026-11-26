using UnityEngine;

/// <summary>
/// Ездовой контроллер для тестовой сцены.
/// W/S - газ/тормоз (назад), A/D - поворот руля, Space - ручник.
///
/// Позиция и вращение колёс берутся из WheelCollider.GetWorldPose: визуал колеса
/// всегда стоит на земле и крутится ровно так, как посчитал физический движок.
///
/// Совпадение узла FBX и ступицы задаётся двумя величинами на каждое колесо:
///   hubLocal  - положение ступицы в локальных координатах узла колеса
///   mountRot  - поворот узла колеса относительно коллайдера
/// (диск «вогнут», origin узла не совпадает со ступицей, особенно у RR)
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class WRXCarController : MonoBehaviour
{
    public WheelCollider[] frontWheels;
    public WheelCollider[] rearWheels;
    // the mesh root of every wheel (Wheel_XX_Rim) - it lives inside the FBX instance
    public Transform[] frontMeshes;
    public Transform[] rearMeshes;
    // position of the hub inside the mesh root, in mesh local space
    public Vector3[] frontHubOffset;
    public Vector3[] rearHubOffset;
    // orientation of the mesh relative to the collider
    public Quaternion[] frontHubRotation;
    public Quaternion[] rearHubRotation;

    public float maxSteerAngle = 32f;
    // the grip limit of the rear tyres is ~1650 N, so more than ~550 Nm at the wheel
    // only produces a burnout (the wheels spin at 13000 rpm and the visual breaks)
    public float maxMotorTorque = 500f;
    public float maxBrakeTorque = 3200f;
    public float maxReverseTorque = 350f;

    // -1 = use the keyboard, >= 0 = scripted throttle (test rig)
    [HideInInspector] public float scriptedThrottle = -1f;
    // клавиатура управляет машиной только пока персонаж в салоне
    [HideInInspector] public bool inputEnabled = true;

    private Rigidbody rb;

    /// <summary>Разрешить или запретить управление машиной с клавиатуры.</summary>
    public void SetInputEnabled(bool value)
    {
        inputEnabled = value;
        if (value) return;
        // снять тягу и тормоза, чтобы машина не уезжала сама
        foreach (var w in frontWheels) { w.motorTorque = 0f; w.brakeTorque = 0f; }
        foreach (var w in rearWheels) { w.motorTorque = 0f; w.brakeTorque = 0f; }
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = new Vector3(0f, 0.25f, 0.05f);
    }

    void FixedUpdate()
    {
        float throttle = scriptedThrottle >= 0f ? scriptedThrottle : (inputEnabled ? Input.GetAxis("Vertical") : 0f);
        float steer = scriptedThrottle >= 0f ? 0f : (inputEnabled ? Input.GetAxis("Horizontal") : 0f);
        float handbrake = scriptedThrottle >= 0f ? 0f : (inputEnabled && Input.GetKey(KeyCode.Space) ? 1f : 0f);

        float steerAngle = maxSteerAngle * steer;
        foreach (WheelCollider w in frontWheels)
            w.steerAngle = steerAngle;

        float forward = Mathf.Max(0f, throttle);
        float backward = Mathf.Max(0f, -throttle);

        foreach (WheelCollider w in rearWheels)
        {
            w.motorTorque = forward * maxMotorTorque - backward * maxReverseTorque;
            w.brakeTorque = handbrake * maxBrakeTorque;
        }
        foreach (WheelCollider w in frontWheels)
            w.brakeTorque = handbrake * maxBrakeTorque;
    }

    void Update()
    {
        for (int i = 0; i < frontWheels.Length; i++)
            ApplyWheel(frontWheels[i], i < frontMeshes.Length ? frontMeshes[i] : null,
                       i < frontHubOffset.Length ? frontHubOffset[i] : Vector3.zero,
                       i < frontHubRotation.Length ? frontHubRotation[i] : Quaternion.identity);
        for (int i = 0; i < rearWheels.Length; i++)
            ApplyWheel(rearWheels[i], i < rearMeshes.Length ? rearMeshes[i] : null,
                       i < rearHubOffset.Length ? rearHubOffset[i] : Vector3.zero,
                       i < rearHubRotation.Length ? rearHubRotation[i] : Quaternion.identity);
    }

    /// <summary>Move the wheel mesh to the pose the physics engine solved for it.</summary>
    void ApplyWheel(WheelCollider wc, Transform mesh, Vector3 hubLocal, Quaternion mountRot)
    {
        if (wc == null || mesh == null) return;
        Vector3 pos;
        Quaternion rot;
        wc.GetWorldPose(out pos, out rot);
        // the mesh keeps its own orientation relative to the collider
        Quaternion meshRot = rot * mountRot;
        // and the hub of the mesh lands exactly on the hub of the collider
        Vector3 meshPos = pos - meshRot * hubLocal;
        mesh.SetPositionAndRotation(meshPos, meshRot);
    }
}
