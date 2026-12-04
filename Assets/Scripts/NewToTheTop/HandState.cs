using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Plain data for one hand. Shared by all the locomotion components so they don't
/// each keep their own copy of "what is this hand doing".
/// </summary>
public class HandState
{
    // Rig
    public Transform t;
    public Transform ray;
    public Transform ghost;
    public Transform visual;
    public LineRenderer line;
    public InputActionProperty input;

    // Grabbing
    public bool grabbing;
    public bool wasPressed;
    public bool hovering;
    public Vector3 point;
    public Vector3 grabNormal;
    public Vector3 approachDir;
    public Vector3 anchor;
    public Vector3 hoverPoint;
    public Vector3 hoverNormal;

    // Visual hand restore info
    public Transform visualParent;
    public Vector3 visualLocalPos;
    public Quaternion visualLocalRot;
    public Vector3 visualLocalScale;
    public bool visualDetached;

    // Grappling gun
    public InputActionProperty grapple;
    public GameObject gun;
    public bool gunMode;      // button held, hand is a gun
    public bool hooked;       // rope is attached
    public Vector3 hookPoint;
    public float ropeLength;

    // Run points (start / checkpoints)
    public RunPoint hoverTarget;   // run point under the ray (null for normal grabbables)
    public RunPoint target;        // run point currently being held
    public bool special;           // holding a run point: fast pull-in, never launches
}
