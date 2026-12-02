using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;
using Leap.PhysicalHands;

// Ownership follows Ultraleap's grab: the moment a local hand grabs the cube (IPhysicalHandGrab),
// this headset asks the server for ownership and gets it, even if the other user is holding it
// (latest grab wins). Letting go changes nothing on the network: the owner keeps the cube and
// Ultraleap's throw / gravity runs on its copy.
// Cooldown: a headset that just lost the cube (the giver) can't take it back for
// regrabCooldown seconds, so the two hands can't keep pulling it back and forth.
public class NetworkOwnershipRequest : NetworkBehaviour, IPhysicalHandGrab
{
    Rigidbody rb;
    readonly HashSet<ContactHand> grabbing = new HashSet<ContactHand>();   // local hands grabbing this cube
    Vector3 lastVel, lastAngVel;

    [Tooltip("Seconds after losing ownership before the same headset may take the cube back.")]
    public float regrabCooldown = 2f;
    readonly Dictionary<ulong, float> lostOwnershipAt = new Dictionary<ulong, float>();   // server only
    Pose resetPose;   // server only: where the admin's Reset puts this object

    [Tooltip("Seconds the object glows in its new owner's colour after ownership changes.")]
    public float ownershipFlashTime = 1f;
    Renderer[] renderers;
    MaterialPropertyBlock block;
    Coroutine flash;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; // valid for kinematic and dynamic
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            NetworkObject.DontDestroyWithOwner = true;   // owner disconnects -> cube returns to the server
            SaveResetPose();                             // default reset point: where it starts in the scene
        }
    }

    public override void OnGainedOwnership() { lastVel = lastAngVel = Vector3.zero; }

    // ---------------------------------------------------------------- ownership flash (everyone sees it)

    protected override void OnOwnershipChanged(ulong previous, ulong current)
    {
        base.OnOwnershipChanged(previous, current);
        if (flash != null) StopCoroutine(flash);
        flash = StartCoroutine(Flash(AdminPanel.OwnerColor(current)));
    }

    IEnumerator Flash(Color c)
    {
        if (renderers == null) { renderers = GetComponentsInChildren<Renderer>(); block = new MaterialPropertyBlock(); }
        for (float t = 0f; t < ownershipFlashTime; t += Time.deltaTime)
        {
            float k = 1f - t / ownershipFlashTime;                 // fade from full colour back to normal
            foreach (var r in renderers)
            {
                var m = r.sharedMaterial;
                if (m == null) continue;
                Color baseCol = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", Color.Lerp(baseCol, c, k));   // URP Lit
                block.SetColor("_Color", Color.Lerp(baseCol, c, k));       // other shaders
                r.SetPropertyBlock(block);
            }
            yield return null;
        }
        foreach (var r in renderers) r.SetPropertyBlock(null);     // back to the original material
        flash = null;
    }

    // ---------------------------------------------------------------- Ultraleap grab events (local hands)

    public void OnHandGrab(ContactHand hand)
    {
        grabbing.Add(hand);
        if (IsSpawned && IsClient && !IsOwner) RequestOwnershipRpc();
    }

    public void OnHandGrabExit(ContactHand hand) => grabbing.Remove(hand);

    [Rpc(SendTo.Server)]
    void RequestOwnershipRpc(RpcParams p = default)
    {
        ulong c = p.Receive.SenderClientId;
        if (OwnerClientId == c) return;
        if (lostOwnershipAt.TryGetValue(c, out float t) && Time.time - t < regrabCooldown) return;   // giver still cooling down
        lostOwnershipAt[OwnerClientId] = Time.time;   // the current owner becomes the giver
        NetworkObject.ChangeOwnership(c);
    }

    // ---------------------------------------------------------------- admin (server only, see AdminPanel)

    public void SaveResetPose() => resetPose = new Pose(transform.position, transform.rotation);

    public void ResetToStart()
    {
        if (IsServer && IsSpawned) StartCoroutine(ResetRoutine());
    }

    IEnumerator ResetRoutine()
    {
        if (!IsOwner) NetworkObject.RemoveOwnership();   // the PC takes the object back from the headset
        yield return new WaitForFixedUpdate();           // let the ownership change settle before moving it
        var nt = GetComponent<NetworkTransform>();
        if (nt != null) nt.Teleport(resetPose.position, resetPose.rotation, transform.localScale);   // jump, no interpolation
        else transform.SetPositionAndRotation(resetPose.position, resetPose.rotation);
        rb.position = resetPose.position;
        rb.rotation = resetPose.rotation;
        rb.linearVelocity = rb.angularVelocity = lastVel = lastAngVel = Vector3.zero;
    }

    // One simulator: the owner's copy is dynamic, every other copy kinematic and driven by the network.
    // Re-applied every step because Ultraleap's grab switches isKinematic itself; when it has to be
    // switched back on for the owner, the last motion is kept so Ultraleap's throw isn't lost.
    void FixedUpdate()
    {
        if (!IsSpawned) return;
        bool kinematic = !IsOwner;
        if (rb.isKinematic != kinematic)
        {
            rb.isKinematic = kinematic;
            if (!kinematic) { rb.linearVelocity = lastVel; rb.angularVelocity = lastAngVel; }
        }
        if (!rb.isKinematic) { lastVel = rb.linearVelocity; lastAngVel = rb.angularVelocity; }
    }
}
