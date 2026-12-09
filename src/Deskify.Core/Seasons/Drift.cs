namespace Deskify.Core.Seasons;

public sealed class Drift
{
    public long Id { get; }
    public float X { get; private set; }
    public float Y { get; private set; }
    public float W { get; private set; }
    public float Cw { get; private set; }
    public float[] Depth { get; private set; } = [];
    public float[] Base { get; private set; } = [];
    public bool[] Hidden { get; private set; } = [];
    public bool Walled { get; }
    public int Layout { get; private set; }

    public Drift(long id, bool walled = false)
    {
        Id = id;
        Walled = walled;
    }

    public int Columns => Depth.Length;

    public float Material
    {
        get
        {
            float m = 0;
            foreach (var d in Depth) m += d;
            return m * Cw;
        }
    }

    public void Place(float x, float y, float w, float radius, float cw)
    {
        var n = Math.Max(1, (int)Math.Ceiling(w / cw));
        if (n != Depth.Length || Math.Abs(cw - Cw) > 0.01f || Math.Abs(w - W) > 0.5f)
        {
            Depth = new float[n];
            Base = new float[n];
            Hidden = new bool[n];
            Layout++;
        }
        X = x; Y = y; W = w; Cw = cw;
        radius = Math.Clamp(radius, 0, w / 2);
        for (int i = 0; i < n; i++)
        {
            var cx = (i + 0.5f) * cw;
            var fromEdge = Math.Min(cx, w - cx);
            if (radius > 0 && fromEdge < radius)
            {
                var k = radius - fromEdge;
                Base[i] = radius - MathF.Sqrt(Math.Max(0, radius * radius - k * k));
            }
            else Base[i] = 0;
        }
    }

    public int Column(float x) => Math.Clamp((int)((x - X) / Cw), 0, Math.Max(0, Depth.Length - 1));
    public bool Covers(float x) => x >= X && x < X + W;

    public float SurfaceAt(float x)
    {
        if (Depth.Length == 0) return Y;
        var i = Column(x);
        return Y + Base[i] - Depth[i];
    }

    public void Add(float x, float area)
    {
        if (Depth.Length == 0 || area <= 0) return;
        var c = Column(x);
        Put(c, area * 0.5f);
        Put(c - 1, area * 0.25f);
        Put(c + 1, area * 0.25f);
    }

    private void Put(int i, float area)
    {
        if (i < 0 || i >= Depth.Length) { Spilled += area; return; }
        Depth[i] += area / Cw;
    }

    public float Spilled { get; private set; }
    public float SpillLeft { get; private set; }
    public float SpillRight { get; private set; }

    public (float Left, float Right) TakeSpill()
    {
        var r = (SpillLeft + Spilled / 2, SpillRight + Spilled / 2);
        SpillLeft = SpillRight = Spilled = 0;
        return r;
    }

    public void Settle(float dt, float melt, float maxDepth)
    {
        var n = Depth.Length;
        if (n == 0) return;
        var step = Cw * 0.7f;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < n - 1; i++) Level(i, i + 1, step);
            for (int i = n - 2; i >= 0; i--) Level(i, i + 1, step);
            if (!Walled)
            {
                var lo = Depth[0] - Base[0] - step;
                if (lo > 0) { var m = Math.Min(Depth[0], lo * 0.5f); Depth[0] -= m; SpillLeft += m * Cw; }
                var hi = Depth[n - 1] - Base[n - 1] - step;
                if (hi > 0) { var m = Math.Min(Depth[n - 1], hi * 0.5f); Depth[n - 1] -= m; SpillRight += m * Cw; }
            }
        }
        var keep = melt > 0 ? MathF.Exp(-melt * dt) : 1;
        var thin = melt > 0 ? 0.03f * dt : 0;
        for (int i = 0; i < n; i++)
        {
            var d = Depth[i] * keep - thin;
            Depth[i] = Math.Clamp(d, 0, maxDepth);
        }
    }

    private void Level(int a, int b, float step)
    {
        var ha = Depth[a] - Base[a];
        var hb = Depth[b] - Base[b];
        var diff = ha - hb;
        if (diff > step)
        {
            var m = Math.Min(Depth[a], (diff - step) / 2);
            Depth[a] -= m; Depth[b] += m;
        }
        else if (-diff > step)
        {
            var m = Math.Min(Depth[b], (-diff - step) / 2);
            Depth[b] -= m; Depth[a] += m;
        }
    }

    public float Dig(float x, float y, float r, float fraction)
    {
        if (Depth.Length == 0) return 0;
        float taken = 0;
        int a = Column(x - r), b = Column(x + r);
        for (int i = a; i <= b; i++)
        {
            var top = Y + Base[i] - Depth[i];
            var bottom = Y + Base[i];
            if (Depth[i] <= 0 || y < top - r || y > bottom + r * 0.5f) continue;
            var m = Depth[i] * fraction;
            Depth[i] -= m;
            taken += m * Cw;
        }
        return taken;
    }

    public void Clear()
    {
        Array.Clear(Depth);
        Spilled = SpillLeft = SpillRight = 0;
    }
}
