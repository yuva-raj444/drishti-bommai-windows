namespace LuckyCharm.Physics;

/// <summary>
/// Fixed-step Verlet rope. The first node is permanently pinned to the desktop
/// anchor; the remaining nodes are free particles joined by inextensible links.
/// </summary>
public sealed class LanyardSimulation
{
    public sealed class Node
    {
        public Vec3 Position;
        public Vec3 Previous;
        public double InverseMass = 1.0;

        public Node(Vec3 position)
        {
            Position = position;
            Previous = position;
        }
    }

    private const double FixedHz = 240.0;
    private const double FixedDt = 1.0 / FixedHz;

    public double Gravity { get; set; } = 8.8;
    public double DampingPer60Hz { get; set; } = 0.987;
    public double Breeze { get; set; } = 0.008;
    public double MaxSpeed { get; set; } = 5.0;
    public int Iterations { get; set; } = 10;

    public IReadOnlyList<Node> Nodes => _nodes;
    public Vec3 Anchor { get; private set; }
    public Vec3 LastDragVelocity { get; private set; }
    public bool IsDragging { get; private set; }
    private Vec3 _grabTarget;
    private Vec3 _grabVelocity;
    private bool _tailGrabbed;

    private readonly List<Node> _nodes = [];
    private readonly List<(int A, int B, double Length)> _segments = [];
    private readonly double _segmentLength;
    private readonly double _charmMass;
    private double _accumulator;
    private double _time;

    public LanyardSimulation(int count = 21, double segmentLength = 0.065)
    {
        _segmentLength = segmentLength;
        _charmMass = 3.8;

        for (var i = 0; i < count; i++)
        {
            var p = new Vec3(0, -i * segmentLength, 0);
            _nodes.Add(new Node(p));
            if (i > 0)
                _segments.Add((i - 1, i, segmentLength));
        }

        if (_nodes.Count > 0)
            _nodes[0].InverseMass = 0.0;

        if (_nodes.Count > 1)
            _nodes[^1].InverseMass = 1.0 / _charmMass;

        Anchor = _nodes.Count > 0 ? _nodes[0].Position : new Vec3(0, 0, 0);
    }

    public void Step(double frameDt)
    {
        frameDt = Math.Clamp(frameDt, 0.0, 0.05);
        _accumulator += frameDt;

        // Never run an unbounded number of physics steps after a breakpoint/window stall.
        var maxAccumulated = FixedDt * 12.0;
        if (_accumulator > maxAccumulated)
            _accumulator = maxAccumulated;

        var steps = 0;
        while (_accumulator >= FixedDt && steps++ < 12)
        {
            SimulateFixedStep(FixedDt);
            _accumulator -= FixedDt;
        }

        LastDragVelocity *= Math.Pow(0.35, Math.Max(frameDt, 0.001));
    }

    private void SimulateFixedStep(double dt)
    {
        _time += dt;

        // Verlet integration. The anchor is never integrated.
        for (var i = 1; i < _nodes.Count; i++)
        {
            var n = _nodes[i];
            var velocity = (n.Position - n.Previous) / dt;

            velocity *= Math.Pow(DampingPer60Hz, dt * 60.0);

            var speed = velocity.Length;
            if (speed > MaxSpeed)
                velocity *= MaxSpeed / speed;

            var wind = new Vec3(
                Math.Sin(_time * 0.75 + i * 0.19) * Breeze,
                0,
                Math.Cos(_time * 0.58 + i * 0.13) * Breeze * 0.35);

            var acceleration = new Vec3(0, -Gravity, 0) + wind;

            n.Previous = n.Position;
            n.Position += velocity * dt + acceleration * (0.5 * dt * dt);
        }

        // While grabbed, the charm itself is kinematically locked to the cursor.
        // The rope remains fully simulated and gravity continues to act on every
        // free rope node. The tail is treated as a temporary pinned endpoint.
        if (_tailGrabbed && _nodes.Count > 1)
        {
            var tail = _nodes[^1];
            tail.Position = _grabTarget;
            tail.Previous = _grabTarget - _grabVelocity * dt;
        }

        _nodes[0].Position = Anchor;
        _nodes[0].Previous = Anchor;

        // Gauss-Seidel distance relaxation. Ten passes are enough for a 20-link rope
        // while remaining very stable at 240 Hz.
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            foreach (var (a, b, length) in _segments)
                SolveSegment(_nodes[a], _nodes[b], length);

            _nodes[0].Position = Anchor;
            _nodes[0].Previous = Anchor;
        }
    }

    private static void SolveSegment(Node a, Node b, double targetLength)
    {
        var delta = b.Position - a.Position;
        var distance = delta.Length;
        if (distance < 1e-9)
            return;

        // The cord is effectively inextensible: restore the exact rest length.
        // Fixed 240 Hz integration keeps this positional correction stable.
        var correction = delta * ((distance - targetLength) / distance);
        var wa = a.InverseMass;
        var wb = b.InverseMass;
        var total = wa + wb;
        if (total <= 0)
            return;

        if (wa > 0)
            a.Position += correction * (wa / total);
        if (wb > 0)
            b.Position -= correction * (wb / total);
    }

    /// <summary>
    /// Locks the charm endpoint to the cursor while keeping the rope physical.
    /// The existing rope physics is not replaced; only the final node is temporarily pinned.
    /// </summary>
    public void BeginTailGrab(Vec3 target)
    {
        if (_nodes.Count == 0)
            return;

        var tail = _nodes[^1];
        _grabTarget = target;
        _grabVelocity = new Vec3(0, 0, 0);
        _tailGrabbed = true;
        IsDragging = true;

        tail.InverseMass = 0.0;
        tail.Position = target;
        tail.Previous = target;
    }

    /// <summary>
    /// Updates the exact cursor-locked endpoint. No spring/lerp is used, so the charm
    /// cannot visibly lag or oscillate while held.
    /// </summary>
    public void UpdateTailGrab(Vec3 target, double dt)
    {
        if (!_tailGrabbed || _nodes.Count == 0)
            return;

        dt = Math.Max(dt, FixedDt);

        // Allow the held charm to stretch the rope up to 50% beyond its rest length.
        // This changes only the interaction target; gravity, damping, timestep,
        // node count and constraint solver remain untouched.
        var fromAnchor = target - Anchor;
        var maxReach = _segmentLength * (_nodes.Count - 1) * 1.50;
        if (fromAnchor.Length > maxReach)
        {
            fromAnchor = fromAnchor / fromAnchor.Length * maxReach;
            target = Anchor + fromAnchor;
        }

        _grabVelocity = (target - _grabTarget) / dt;
        var maxSpeed = 30.0;
        var speed = _grabVelocity.Length;
        if (speed > maxSpeed)
            _grabVelocity *= maxSpeed / speed;

        _grabTarget = target;
        var tail = _nodes[^1];
        tail.Position = target;
        tail.Previous = target - _grabVelocity * dt;
    }

    /// <summary>
    /// Releases the temporary tail pin and transfers the cursor velocity into the
    /// original Verlet state so the charm falls naturally using the existing physics.
    /// </summary>
    public void ReleaseTailGrab()
    {
        if (_nodes.Count == 0)
            return;

        var tail = _nodes[^1];
        tail.InverseMass = 1.0 / _charmMass;
        tail.Position = _grabTarget;
        tail.Previous = tail.Position - _grabVelocity * FixedDt;

        _tailGrabbed = false;
        IsDragging = false;
    }

    /// <summary>
    /// Applies a physical drag to the lower part of the rope. The anchor remains fixed.
    /// </summary>
    public void PushBody(double x, double y, double z = 0)
    {
        var impulse = new Vec3(x, y, z);
        LastDragVelocity = impulse;

        for (var i = 1; i < _nodes.Count; i++)
        {
            var t = (double)i / (_nodes.Count - 1);
            // Almost no force near the anchor, strongest at the charm.
            var influence = Math.Pow(t, 1.7);
            var n = _nodes[i];
            n.Position += impulse * influence;
            n.Previous -= impulse * influence;
        }

        IsDragging = true;
    }

    public void EndDrag()
    {
        IsDragging = false;
    }

    /// <summary>
    /// Moves the charm end toward a cursor target while preserving the pinned anchor.
    /// This is used only while the user is holding the charm; release restores free motion.
    /// </summary>
    public void DragTailTo(Vec3 target, double follow = 0.78)
    {
        if (_nodes.Count == 0)
            return;

        IsDragging = true;
        var tail = _nodes[^1];
        var desired = target;
        var delta = desired - tail.Position;
        var move = delta * Math.Clamp(follow, 0.0, 1.0);

        var before = tail.Position;
        tail.Position += move;
        tail.Previous = tail.Position - (tail.Position - before) * 1.4;

        // Keep the tail from moving more than a physically plausible rope length from anchor.
        var fromAnchor = tail.Position - Anchor;
        var maxLength = _segmentLength * (_nodes.Count - 1) * 1.02;
        if (fromAnchor.Length > maxLength)
        {
            fromAnchor = fromAnchor / fromAnchor.Length * maxLength;
            tail.Position = Anchor + fromAnchor;
        }
    }

    public void SetAnchor(Vec3 anchor)
    {
        var delta = anchor - Anchor;
        Anchor = anchor;

        if (_nodes.Count == 0)
            return;

        _nodes[0].Position = anchor;
        _nodes[0].Previous = anchor;

        // Translate the upper part only when the actual desktop anchor changes.
        if (delta.Length > 1e-9)
        {
            for (var i = 1; i < _nodes.Count; i++)
            {
                var t = 1.0 - (double)i / (_nodes.Count - 1);
                _nodes[i].Position += delta * t;
                _nodes[i].Previous += delta * t;
            }
        }
    }

    public void Reset()
    {
        _time = 0;
        _accumulator = 0;
        LastDragVelocity = new Vec3(0, 0, 0);
        IsDragging = false;
        _tailGrabbed = false;
        _grabTarget = Anchor;
        _grabVelocity = new Vec3(0, 0, 0);

        if (_nodes.Count > 1)
            _nodes[^1].InverseMass = 1.0 / _charmMass;

        for (var i = 0; i < _nodes.Count; i++)
        {
            var p = Anchor + new Vec3(0, -i * _segmentLength, 0);
            _nodes[i].Position = p;
            _nodes[i].Previous = p;
        }
    }
}
