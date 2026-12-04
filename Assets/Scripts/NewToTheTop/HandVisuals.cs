using UnityEngine;

/// <summary>
/// Everything you see for the hands: visual hands that stick to surfaces while grabbing,
/// ghost hand previews, and the laser / grapple rope lines.
/// </summary>
public class HandVisuals : MonoBehaviour
{
    [Header("Visual Hands (child of the tracked hand, NOT the tracked object itself)")]
    public Transform leftVisualHand;
    public Transform rightVisualHand;
    public Vector3 visualRotationOffset = Vector3.zero;
    public float visualSurfaceOffset = 0.02f;

    [Header("Laser / Ghost Hand Preview")]
    public bool showLasers = true;
    public Material laserMaterial;
    public Color laserColor = new Color(1f, 0.2f, 0.2f, 0.8f);
    public float laserWidth = 0.006f;
    public Transform leftGhostHand;       // shown on the surface whenever a hand can grab (use a separate object per hand)
    public Transform rightGhostHand;
    public Material ghostMaterial;        // optional, e.g. transparent white. Applied to all ghost renderers

    GrabLocomotion owner;
    GrappleGun grapple;
    HandState left, right;

    public void Init(GrabLocomotion owner, GrappleGun grapple, HandState left, HandState right)
    {
        this.owner = owner;
        this.grapple = grapple;
        this.left = left;
        this.right = right;

        Bind(left, leftVisualHand, leftGhostHand);
        Bind(right, rightVisualHand, rightGhostHand);
        SetupGhosts();

        // Lines are always created: they're the laser, and also the grapple rope
        left.line = CreateLaser(left.t);
        right.line = CreateLaser(right.t);
    }

    void Bind(HandState h, Transform visual, Transform ghost)
    {
        h.visual = visual;
        h.ghost = ghost;

        if (visual != null)
        {
            h.visualParent = visual.parent;
            h.visualLocalPos = visual.localPosition;
            h.visualLocalRot = visual.localRotation;
            h.visualLocalScale = visual.localScale;
        }
    }

    void SetupGhosts()
    {
        // Take ghosts out of any parent so nothing can hide or move them
        if (left.ghost != null) left.ghost.SetParent(null, true);
        if (right.ghost != null) right.ghost.SetParent(null, true);

        if (left.ghost != null && left.ghost == right.ghost)
        {
            Debug.LogWarning("HandVisuals: Left and Right Ghost Hand are the SAME object. Making a mirrored copy for the left hand.", this);
            left.ghost = MirroredCopy(right.ghost);
        }
        else if (left.ghost == null && right.ghost != null)
        {
            Debug.LogWarning("HandVisuals: Left Ghost Hand is empty. Making a mirrored copy of the right one.", this);
            left.ghost = MirroredCopy(right.ghost);
        }
        else if (right.ghost == null && left.ghost != null)
        {
            Debug.LogWarning("HandVisuals: Right Ghost Hand is empty. Making a mirrored copy of the left one.", this);
            right.ghost = MirroredCopy(left.ghost);
        }
        else if (left.ghost == null && right.ghost == null)
        {
            Debug.LogWarning("HandVisuals: no Ghost Hands assigned.", this);
            return;
        }

        foreach (var h in new[] { left, right })
        {
            if (h.ghost == null) continue;

            if (ghostMaterial != null)
                foreach (var r in h.ghost.GetComponentsInChildren<Renderer>(true))
                    r.sharedMaterial = ghostMaterial;

            h.ghost.gameObject.SetActive(false);
        }
    }

    Transform MirroredCopy(Transform source)
    {
        var copy = Instantiate(source.gameObject).transform;
        copy.name = source.name + " (mirrored)";
        Vector3 s = copy.localScale;
        copy.localScale = new Vector3(-s.x, s.y, s.z);
        return copy;
    }

    LineRenderer CreateLaser(Transform parent)
    {
        var go = new GameObject("Laser");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.startWidth = lr.endWidth = laserWidth;
        lr.startColor = lr.endColor = laserColor;
        lr.material = laserMaterial != null ? laserMaterial : new Material(Shader.Find("Sprites/Default"));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    // ---------- Visual hands ----------

    public void SpawnVisualOnSurface(HandState h)
    {
        if (h.visual == null) return;

        Vector3 up = Mathf.Abs(Vector3.Dot(h.grabNormal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
        Quaternion rot = Quaternion.LookRotation(-h.grabNormal, up) * Quaternion.Euler(visualRotationOffset);

        h.visual.SetParent(null, true);
        h.visual.SetPositionAndRotation(h.point + h.grabNormal * visualSurfaceOffset, rot);
        h.visualDetached = true;
    }

    public void RestoreVisual(HandState h)
    {
        if (h.visual == null || !h.visualDetached) return;

        h.visual.SetParent(h.visualParent, false);
        h.visual.localPosition = h.visualLocalPos;
        h.visual.localRotation = h.visualLocalRot;
        h.visual.localScale = h.visualLocalScale;
        h.visualDetached = false;
    }

    public void RestoreAll()
    {
        if (left != null) RestoreVisual(left);
        if (right != null) RestoreVisual(right);
    }

    // ---------- Lasers / ghosts ----------

    public void Draw(HandState h)
    {
        Vector3 origin = h.ray.position;
        Vector3 end;
        Color c;

        if (h.gunMode)
        {
            // Rope when hooked, otherwise the aim line
            end = h.hooked ? h.hookPoint : origin + h.ray.forward * grapple.grappleDistance;
            c = grapple.grappleColor;
        }
        else
        {
            end = h.hovering ? h.hoverPoint : origin + h.ray.forward * owner.grabDistance;
            c = laserColor;
        }

        bool showLine = !h.grabbing && (h.gunMode || showLasers);

        if (h.line != null)
        {
            h.line.enabled = showLine;
            if (showLine)
            {
                h.line.SetPosition(0, origin);
                h.line.SetPosition(1, end);
                h.line.startColor = h.line.endColor = c;
            }
        }

        // Ghost hand: visible on the surface whenever this hand is in range to grab
        if (h.ghost != null)
        {
            bool showGhost = h.hovering && !h.grabbing && !h.gunMode;
            if (h.ghost.gameObject.activeSelf != showGhost)
                h.ghost.gameObject.SetActive(showGhost);

            if (showGhost)
            {
                Vector3 up = Mathf.Abs(Vector3.Dot(h.hoverNormal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                h.ghost.SetPositionAndRotation(
                    h.hoverPoint + h.hoverNormal * visualSurfaceOffset,
                    Quaternion.LookRotation(-h.hoverNormal, up) * Quaternion.Euler(visualRotationOffset));
            }
        }
    }
}
