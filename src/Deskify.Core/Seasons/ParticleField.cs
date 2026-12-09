namespace Deskify.Core.Seasons;

public enum ObstacleKind : byte
{
    Card,
    Window,
    Cover,
}

public readonly record struct Obstacle(long Id, float X, float Y, float W, float H, float Radius, ObstacleKind Kind = ObstacleKind.Card)
{
    public bool Contains(float x, float y) => x >= X && x < X + W && y >= Y && y < Y + H;
}

public enum ParticleState : byte { Falling, Sliding, Resting, Melting, Dead }

public struct Particle
{
    public float X, Y;
    public float Vx, Vy;
    public float Size;
    public float Depth;
    public float Sway, Freq, Phase;
    public float Angle, Spin;
    public float Flip;
    public float Alpha;
    public float Life;
    public float RestDx, RestDy;
    public long On;
    public long Through;
    public ParticleState State;
    public byte Tint;
    public bool Hidden;
    public int Version;
}

public sealed class ParticleField
{
    public const int MaxParticles = 1600;
    public const int MaxBits = 900;
    public static readonly int Tints = 5;
    public const byte DotTint = 250, LumpTint = 251, WiltTint = 254;

    public EffectKind Kind { get; }
    public Particle[] Items { get; } = new Particle[MaxParticles];
    public int Count { get; private set; }
    public Particle[] Rest { get; } = new Particle[MaxParticles];
    public int RestCount { get; private set; }
    public Particle[] Bits { get; } = new Particle[MaxBits];
    public int BitsCount { get; private set; }
    public int Total => Count + RestCount + BitsCount;
    public ref Particle At(int i) =>
        ref i < Count ? ref Items[i] : ref i < Count + RestCount ? ref Rest[i - Count] : ref Bits[i - Count - RestCount];

    public IReadOnlyCollection<Drift> Drifts => _drifts.Values;

    public float Width { get; private set; } = 1920;
    public float Height { get; private set; } = 1080;
    public float Ground { get; private set; } = 1080;
    public float WindPx { get; private set; }
    public bool AutoFill { get; set; } = true;

    private readonly Random _rng;
    private Obstacle[] _obstacles = [];
    private readonly Dictionary<long, (float X, float Y, float W, float H)> _was = [];
    private readonly Dictionary<long, Drift> _drifts = [];
    private SeasonSettings _s = new();
    private float _scale = 1;
    private double _time;
    private int _versions;
    private float _cursorX = float.NaN, _cursorY, _cursorVx, _cursorVy;

    public ParticleField(EffectKind kind, int seed = 0)
    {
        Kind = kind;
        _rng = seed == 0 ? new Random() : new Random(seed);
    }

    public IReadOnlyList<Obstacle> Obstacles => _obstacles;
    private bool Snow => Kind == EffectKind.Snow;
    private float Cw => 3 * _scale;

    public void Configure(SeasonSettings s, float scale)
    {
        _s = s;
        _scale = Math.Clamp(scale, 0.5f, 4);
        PlaceGround();
        Refill();
    }

    public void Resize(float width, float height, float ground)
    {
        var first = Count == 0;
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Ground = Math.Clamp(ground, 1, Height);
        PlaceGround();
        if (!first) Refill();
    }

    private void PlaceGround()
    {
        if (!_drifts.TryGetValue(0, out var g)) _drifts[0] = g = new Drift(0, walled: true);
        g.Place(0, Ground, Width, 0, Cw);
    }

    public void Clear()
    {
        foreach (var d in _drifts.Values) d.Clear();
        RestCount = 0;
        BitsCount = 0;
    }

    public void SetObstacles(IReadOnlyList<Obstacle> obstacles)
    {
        var next = obstacles.Where(o => o.W > 1 && o.H > 1).ToArray();
        var now = next.ToDictionary(o => o.Id, o => (o.X, o.Y, o.W, o.H));
        foreach (var (id, old) in _was)
        {
            var moved = !now.TryGetValue(id, out var cur) || Math.Abs(cur.X - old.X) + Math.Abs(cur.Y - old.Y) > 1.5f
                || Math.Abs(cur.W - old.W) > 0.5f;
            if (!moved) continue;
            var gone = !now.ContainsKey(id);
            float vx = gone ? 0 : (cur.X - old.X) * 10, vy = gone ? 0 : (cur.Y - old.Y) * 10;
            Shed(id, vx, vy, gone);
        }
        _was.Clear();
        foreach (var (id, r) in now) _was[id] = r;
        _obstacles = next;
        foreach (var o in _obstacles)
        {
            if (o.Kind == ObstacleKind.Cover) continue;
            if (!_drifts.TryGetValue(o.Id, out var d)) _drifts[o.Id] = d = new Drift(o.Id);
            d.Place(o.X, o.Y, o.W, Math.Min(o.Radius, Math.Min(o.W, o.H) / 2), Cw);
        }
        foreach (var id in _drifts.Keys.Where(id => id != 0 && !now.ContainsKey(id)).ToList()) _drifts.Remove(id);
        UpdateHidden();
    }

    private void UpdateHidden()
    {
        for (int k = 0; k < _obstacles.Length; k++)
        {
            if (!_drifts.TryGetValue(_obstacles[k].Id, out var d)) continue;
            for (int i = 0; i < d.Columns; i++) d.Hidden[i] = Occluded(k, d.X + (i + 0.5f) * d.Cw, d.Y - 1);
        }
    }

    private bool Occluded(int k, float x, float y)
    {
        for (int j = 0; j < k && j < _obstacles.Length; j++)
            if (_obstacles[j].Contains(x, y)) return true;
        return false;
    }

    private int IndexOf(long id)
    {
        for (int i = 0; i < _obstacles.Length; i++) if (_obstacles[i].Id == id) return i;
        return -1;
    }

    private void Shed(long id, float vx, float vy, bool gone)
    {
        if (_drifts.TryGetValue(id, out var d) && d.Material > 0)
        {
            for (int i = 0; i < d.Columns; i++)
            {
                var area = d.Depth[i] * d.Cw;
                if (area <= 0) continue;
                var x = d.X + (i + 0.5f) * d.Cw;
                var y = d.Y + d.Base[i] - d.Depth[i] / 2;
                _lumpCarry += area;
                var lump = (5 + 4 * (float)_rng.NextDouble()) * _scale;
                if (_lumpCarry >= lump * lump * 0.6f)
                {
                    AddBit(x, y, vx * Rnd(0.6f, 1.1f) + Rnd(-20, 20) * _scale, Math.Min(vy, 0) * 0.6f - Rnd(0, 40) * _scale, lump, 6, LumpTint, _lumpCarry, from: id);
                    _lumpCarry = 0;
                }
            }
            d.Clear();
        }
        for (int i = 0; i < RestCount; i++)
        {
            ref var p = ref Rest[i];
            if (p.On != id) continue;
            Launch(ref p, vx * Rnd(0.5f, 1) + Rnd(-30, 30) * _scale, Math.Min(vy, 0) * 0.5f - Rnd(0, 30) * _scale);
            RemoveRest(ref i);
        }
    }

    private float _lumpCarry;

    public void SetCursor(float x, float y, float dt)
    {
        if (float.IsNaN(x) || float.IsNaN(_cursorX) || dt <= 0) { _cursorVx = _cursorVy = 0; }
        else
        {
            var k = 1 - MathF.Exp(-dt * 20);
            _cursorVx += ((x - _cursorX) / dt - _cursorVx) * k;
            _cursorVy += ((y - _cursorY) / dt - _cursorVy) * k;
        }
        _cursorX = x;
        _cursorY = y;
    }

    public int TargetCount
    {
        get
        {
            var area = Width * Height / (_scale * _scale) / (1920f * 1080f);
            var i = (float)_s.Intensity;
            if (_s.Variable)
            {
                var t = (float)_time;
                var v = 0.5f + 0.5f * MathF.Sin(t / 47f) * MathF.Cos(t / 113f + 0.7f);
                i *= 0.25f + 1.0f * v;
            }
            var n = Kind switch
            {
                EffectKind.Snow => 40 + 560 * i,
                EffectKind.Rain => 40 + 460 * i,
                EffectKind.Leaves => 6 + 54 * i,
                _ => 10 + 110 * i,
            };
            return Math.Clamp((int)(n * Math.Clamp(area, 0.3f, 4)), 3, MaxParticles);
        }
    }

    private void Refill()
    {
        if (!AutoFill) return;
        var target = TargetCount;
        var initial = Count == 0;
        while (Count < target) Spawn(ref Items[Count++], initial);
    }

    public ref Particle Add(float x, float y, float size = 6)
    {
        ref var p = ref Items[Count++];
        p = default;
        p.Version = ++_versions;
        p.X = x; p.Y = y; p.Size = size; p.Depth = 1; p.Alpha = 1; p.Flip = 1;
        p.Through = Inside(x, y, size / 2);
        return ref p;
    }


    private float FallSpeed(float depth) => Kind switch
    {
        EffectKind.Snow => 28 + 50 * depth,
        EffectKind.Rain => 900 + 500 * depth,
        EffectKind.Leaves => 45 + 40 * depth,
        _ => 30 + 28 * depth,
    } * (float)_s.Speed * _scale;

    private float WindGain => Kind switch
    {
        EffectKind.Snow => 70,
        EffectKind.Rain => 420,
        EffectKind.Leaves => 120,
        _ => 90,
    } * _scale;

    private static float Radius(in Particle p, EffectKind kind) => kind switch
    {
        EffectKind.Rain => 1,
        EffectKind.Leaves => p.Size * 0.28f,
        _ => p.Size / 2,
    };

    private float Rnd(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

    private void Spawn(ref Particle p, bool anywhere)
    {
        p = default;
        p.Version = ++_versions;
        p.Depth = 0.4f + 0.6f * MathF.Pow(Rnd(0, 1), 1.4f);
        var size = (float)_s.Size * _scale;
        p.Size = Kind switch
        {
            EffectKind.Snow => (2.2f + 4.3f * p.Depth) * size,
            EffectKind.Rain => (14 + 12 * p.Depth) * size,
            EffectKind.Leaves => (12 + 8 * p.Depth) * size,
            _ => (6 + 4 * p.Depth) * size,
        };
        p.Sway = Kind switch
        {
            EffectKind.Snow => Rnd(6, 16) * p.Depth,
            EffectKind.Rain => 0,
            EffectKind.Leaves => Rnd(30, 60),
            _ => Rnd(20, 40),
        } * _scale;
        p.Freq = Kind == EffectKind.Snow ? Rnd(0.6f, 1.4f) : Rnd(0.5f, 1f);
        p.Phase = Rnd(0, MathF.Tau);
        p.Spin = Kind is EffectKind.Leaves or EffectKind.Blossom ? Rnd(-120, 120) : 0;
        p.Angle = Rnd(0, 360);
        p.Flip = 1;
        p.Tint = (byte)_rng.Next(Tints);
        p.Alpha = BaseAlpha(p.Depth);
        var drift = Math.Abs((float)_s.Wind) * Width * 0.35f;
        var left = _s.Wind > 0 ? -drift : 0;
        var right = Width + (_s.Wind < 0 ? drift : 0);
        p.X = Rnd(left - 20, right + 20);
        p.Y = anywhere ? Rnd(-Height * 0.1f, Height) : Rnd(-p.Size - 60 * _scale, -p.Size);
        p.Vy = FallSpeed(p.Depth);
        p.Through = Inside(p.X, p.Y, Radius(p, Kind));
    }

    private float BaseAlpha(float depth) => (float)_s.Opacity * (Kind == EffectKind.Snow ? 0.5f + 0.5f * depth : Kind == EffectKind.Rain ? 0.35f + 0.4f * depth : 0.75f + 0.25f * depth);

    private long Inside(float x, float y, float r)
    {
        foreach (var o in _obstacles)
            if (x > o.X - r && x < o.X + o.W + r && y > o.Y - r && y < o.Y + o.H + r) return o.Id;
        return 0;
    }

    private bool Find(long id, out Obstacle o)
    {
        foreach (var x in _obstacles)
            if (x.Id == id) { o = x; return true; }
        o = default;
        return false;
    }

    private bool Lands(in Obstacle o) => o.Kind switch
    {
        ObstacleKind.Card => _s.CollideWidgets,
        ObstacleKind.Window => _s.LandOnWindows,
        _ => false,
    };


    public void Step(float dt)
    {
        dt = Math.Clamp(dt, 0, 0.1f);
        _time += dt;
        var t = (float)_time;
        var gust = _s.Gusts ? 0.45f * MathF.Sin(t * 0.23f) * Math.Max(0, MathF.Sin(t * 0.071f + 1.3f)) + 0.12f * MathF.Sin(t * 0.9f) : 0;
        WindPx = ((float)_s.Wind + gust) * WindGain;
        var target = TargetCount;
        if (AutoFill) Refill();

        for (int i = 0; i < Count; i++)
        {
            ref var p = ref Items[i];
            switch (p.State)
            {
                case ParticleState.Falling: Fall(ref p, dt, t); break;
                case ParticleState.Sliding: Slide(ref p, dt); break;
                case ParticleState.Melting: if (!Melt(ref p, dt)) p.State = ParticleState.Dead; break;
            }
            if (p.State != ParticleState.Dead || !AutoFill) continue;
            if (Count > target)
            {
                p = Items[--Count];
                p.Version = ++_versions;
                i--;
            }
            else Spawn(ref p, false);
        }

        for (int i = 0; i < RestCount; i++)
        {
            ref var p = ref Rest[i];
            if (!(p.State == ParticleState.Resting ? Lie(ref p, dt) : Melt(ref p, dt))) RemoveRest(ref i);
        }

        StepBits(dt);
        StepDrifts(dt);
        if (_s.CursorPlay && !float.IsNaN(_cursorX)) Play(dt);
    }

    private void RemoveRest(ref int i)
    {
        Rest[i] = Rest[--RestCount];
        Rest[i].Version = ++_versions;
        i--;
    }

    private void Fall(ref Particle p, float dt, float t)
    {
        var sway = p.Sway * MathF.Cos(t * p.Freq * MathF.Tau / 2 + p.Phase);
        var target = WindPx * (0.5f + 0.5f * p.Depth) + sway;
        var follow = Kind == EffectKind.Rain ? 1 : 1 - MathF.Exp(-dt * 3);
        p.Vx += (target - p.Vx) * follow;
        var fall = FallSpeed(p.Depth);
        p.Vy += (fall - p.Vy) * (1 - MathF.Exp(-dt * 4));
        var prevY = p.Y;
        p.X += p.Vx * dt;
        p.Y += p.Vy * dt;
        p.Angle += p.Spin * dt;
        if (Kind is EffectKind.Leaves or EffectKind.Blossom) p.Flip = MathF.Cos(t * p.Freq * 2.2f + p.Phase);

        var r = Radius(p, Kind);
        Collide(ref p, r, prevY);
        if (p.State != ParticleState.Falling) return;

        if (_s.LandOnGround)
        {
            var ground = _drifts[0];
            var surface = Snow && _s.Settle ? ground.SurfaceAt(p.X) : Ground;
            if (p.Y + r >= surface && p.X >= 0 && p.X < Width)
            {
                p.Y = surface - r;
                Land(ref p, 0, ground, 0);
                return;
            }
        }
        if (p.Y - p.Size > Height) { p.State = ParticleState.Dead; return; }
        var margin = Math.Abs((float)_s.Wind) * Width * 0.35f + 60 * _scale;
        if (p.X < -margin) p.X += Width + 2 * margin;
        else if (p.X > Width + margin) p.X -= Width + 2 * margin;
    }

    private void Collide(ref Particle p, float r, float prevY)
    {
        if (p.Through != 0)
        {
            if (Find(p.Through, out var g) && p.X > g.X - r && p.X < g.X + g.W + r && p.Y > g.Y - r && p.Y < g.Y + g.H + r) return;
            p.Through = 0;
        }
        for (int k = 0; k < _obstacles.Length; k++)
        {
            var o = _obstacles[k];
            float L = o.X - r, R = o.X + o.W + r, T = o.Y - r, B = o.Y + o.H + r;
            if (p.X <= L || p.X >= R) continue;
            var drift = _drifts.GetValueOrDefault(o.Id);
            var top = (drift is not null && Snow && _s.Settle && drift.Covers(p.X) ? drift.SurfaceAt(p.X) : o.Y) - r;
            if (p.Y < Math.Min(T, top)) continue;
            var landsHere = Lands(o);
            if (landsHere && prevY <= top + 0.5f && p.Y >= top)
            {
                if (Occluded(k, p.X, o.Y - 1)) { p.Through = o.Id; return; }
                var rad = Math.Min(o.Radius, Math.Min(o.W, o.H) / 2) + r;
                var onCurve = p.X < L + rad || p.X > R - rad;
                var deep = drift is not null && drift.Covers(p.X) && drift.Depth[drift.Column(p.X)] > 1;
                if (onCurve && !deep)
                {
                    StartSlide(ref p, o, r);
                    return;
                }
                p.Y = top;
                Land(ref p, o.Id, drift, o.X);
                return;
            }
            if (p.Y >= B) continue;
            if (o.Kind == ObstacleKind.Card && landsHere && !Occluded(k, p.X, p.Y))
            {
                var rad = Math.Min(o.Radius, Math.Min(o.W, o.H) / 2) + r;
                var cx = Math.Clamp(p.X, L + rad, R - rad);
                var cy = Math.Clamp(p.Y, T + rad, B - rad);
                float dx = p.X - cx, dy = p.Y - cy;
                if (dx * dx + dy * dy > rad * rad) continue;
                if (dy < 0 && dx != 0) { StartSlide(ref p, o, r); return; }
                p.X = p.X < o.X + o.W / 2 ? L - 0.5f : R + 0.5f;
                p.Vx = 0;
                return;
            }
            p.Through = o.Id;
            return;
        }
    }

    private void StartSlide(ref Particle p, in Obstacle o, float r)
    {
        if (Kind == EffectKind.Rain) { Splash(p.X, o.Y, p.Vx); p.State = ParticleState.Dead; return; }
        float L = o.X - r, R = o.X + o.W + r, T = o.Y - r;
        var rad = Math.Min(o.Radius, Math.Min(o.W, o.H) / 2) + r;
        var left = p.X < o.X + o.W / 2;
        float cx = left ? L + rad : R - rad, cy = T + rad;
        float dx = p.X - cx, dy = Math.Min(p.Y - cy, -0.01f);
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist < 0.001f) { dx = left ? -1 : 1; dy = -1; dist = MathF.Sqrt(2); }
        float nx = dx / dist, ny = dy / dist;
        p.X = cx + nx * rad;
        p.Y = cy + ny * rad;
        p.State = ParticleState.Sliding;
        p.On = o.Id;
        var speed = Math.Max(20 * _scale, Math.Abs(p.Vx * -ny + p.Vy * nx));
        float tx = -ny, ty = nx;
        if (ty < 0) { tx = -tx; ty = -ty; }
        p.Vx = tx * speed;
        p.Vy = ty * speed;
    }

    private void Land(ref Particle p, long on, Drift? drift, float obstacleX)
    {
        if (Kind == EffectKind.Rain)
        {
            Splash(p.X, p.Y, p.Vx);
            p.State = ParticleState.Dead;
            return;
        }
        if (!_s.Settle)
        {
            p.State = ParticleState.Melting;
            p.Life = 0.35f;
            p.On = 0;
            return;
        }
        if (Snow && drift is not null)
        {
            var area = MathF.PI * p.Size * p.Size / 4 * 0.9f;
            drift.Add(p.X, area);
            p.State = ParticleState.Dead;
            return;
        }
        var cap = Math.Max(1, Math.Max(Count, 8) / 2);
        if (RestCount >= cap) { p.State = ParticleState.Dead; return; }
        ref var r = ref Rest[RestCount++];
        r = p;
        r.Version = ++_versions;
        r.State = ParticleState.Resting;
        r.On = on;
        r.RestDx = r.X - obstacleX;
        r.Vx = r.Vy = 0;
        r.Spin = 0;
        r.Flip = r.Flip >= 0 ? Math.Max(0.35f, r.Flip) : Math.Min(-0.35f, r.Flip);
        r.RestDy = on != 0 && Find(on, out var o) ? o.Y - r.Y : 0;
        r.Life = Kind switch
        {
            EffectKind.Snow => Rnd(8, 16),
            EffectKind.Leaves => Rnd(6, 12),
            _ => Rnd(5, 9),
        };
        p.State = ParticleState.Dead;
    }

    private void Slide(ref Particle p, float dt)
    {
        if (!Find(p.On, out var o)) { p.State = ParticleState.Falling; p.On = 0; return; }
        var r = Radius(p, Kind);
        float L = o.X - r, R = o.X + o.W + r, T = o.Y - r;
        var rad = Math.Min(o.Radius, Math.Min(o.W, o.H) / 2) + r;
        var left = p.X < o.X + o.W / 2;
        float cx = left ? L + rad : R - rad, cy = T + rad;
        float dx = p.X - cx, dy = p.Y - cy;
        var dist = Math.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        float nx = dx / dist, ny = dy / dist;
        float tx = -ny, ty = nx;
        if (ty < 0) { tx = -tx; ty = -ty; }
        var speed = p.Vx * tx + p.Vy * ty;
        speed += 600 * _scale * ty * dt;
        speed *= MathF.Exp(-dt * 1.5f);
        p.X += tx * speed * dt;
        p.Y += ty * speed * dt;
        dx = p.X - cx; dy = p.Y - cy;
        dist = Math.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        p.X = cx + dx / dist * rad;
        p.Y = cy + dy / dist * rad;
        p.Vx = tx * speed;
        p.Vy = ty * speed;
        p.Angle += p.Spin * dt;
        if (p.Y >= cy || (left ? p.X <= L + 0.5f : p.X >= R - 0.5f))
        {
            p.X = left ? Math.Min(p.X, L - 0.5f) : Math.Max(p.X, R + 0.5f);
            p.State = ParticleState.Falling;
            p.On = 0;
        }
    }

    private bool Lie(ref Particle p, float dt)
    {
        if (p.On != 0)
        {
            var k = IndexOf(p.On);
            if (k < 0) return false;
            var o = _obstacles[k];
            p.X = o.X + p.RestDx;
            p.Y = o.Y - p.RestDy;
            p.Hidden = Occluded(k, p.X, o.Y - 1);
        }
        p.Life -= dt;
        if (Kind == EffectKind.Blossom && _s.WiltPetals && p.Life < 3 && p.Tint != WiltTint)
        {
            p.Tint = WiltTint;
            p.Version = ++_versions;
        }
        if (p.Life <= 0)
        {
            p.State = ParticleState.Melting;
            p.Life = Kind == EffectKind.Snow ? 1.6f : 0.8f;
        }
        return true;
    }

    private bool Melt(ref Particle p, float dt)
    {
        if (p.On != 0 && Find(p.On, out var o)) { p.X = o.X + p.RestDx; p.Y = o.Y - p.RestDy; }
        var total = p.State == ParticleState.Melting && p.On == 0 && p.Life <= 0.35f ? 0.35f : Kind == EffectKind.Snow ? 1.6f : 0.8f;
        p.Life -= dt;
        p.Alpha = BaseAlpha(p.Depth) * Math.Clamp(p.Life / total, 0, 1);
        return p.Life > 0;
    }

    private void Launch(ref Particle p, float vx, float vy)
    {
        if (Count >= MaxParticles) return;
        ref var f = ref Items[Count++];
        f = p;
        f.State = ParticleState.Falling;
        f.On = 0;
        f.Hidden = false;
        f.Vx = vx;
        f.Vy = vy;
        f.Spin = Rnd(-200, 200);
        f.Alpha = BaseAlpha(f.Depth);
        f.Through = Inside(f.X, f.Y, Radius(f, Kind));
        f.Version = ++_versions;
    }


    private void StepDrifts(float dt)
    {
        if (!Snow) return;
        var melt = _s.Melt ? 0.012f : 0;
        foreach (var d in _drifts.Values)
        {
            var max = (d.Id == 0 ? 70 : 26) * _scale;
            d.Settle(dt, melt, max);
            var (left, right) = d.TakeSpill();
            Pour(d.X - 1.5f * _scale, d.Y, left, -1, d.Id);
            Pour(d.X + d.W + 1.5f * _scale, d.Y, right, 1, d.Id);
        }
    }

    private float _pourLeft, _pourRight;

    private void Pour(float x, float y, float area, int side, long from)
    {
        if (area <= 0) return;
        ref var carry = ref side < 0 ? ref _pourLeft : ref _pourRight;
        carry += area;
        var grain = 3.2f * _scale;
        while (carry >= grain * grain)
        {
            carry -= grain * grain;
            AddBit(x, y + Rnd(-2, 2) * _scale, side * Rnd(5, 25) * _scale, Rnd(0, 20) * _scale, grain, 8, LumpTint, grain * grain, from);
        }
    }


    private void AddBit(float x, float y, float vx, float vy, float size, float life, byte tint, float material = 0, long from = 0)
    {
        if (BitsCount >= MaxBits) return;
        ref var b = ref Bits[BitsCount++];
        b = default;
        b.Version = ++_versions;
        b.X = x; b.Y = y; b.Vx = vx; b.Vy = vy; b.Size = size; b.Life = life; b.Tint = tint;
        b.Depth = 1; b.Flip = 1;
        b.Alpha = (float)_s.Opacity * (tint == DotTint && Kind == EffectKind.Rain ? 0.7f : 0.95f);
        b.RestDx = material;
        b.RestDy = life;
        b.Through = from;
    }

    private void Splash(float x, float y, float vx)
    {
        var n = _rng.Next(2, 5);
        for (int i = 0; i < n; i++)
            AddBit(x, y - 1, vx * 0.15f + Rnd(-70, 70) * _scale, -Rnd(60, 190) * _scale, Rnd(1.6f, 2.6f) * _scale, Rnd(0.25f, 0.5f), DotTint);
    }

    private void Powder(float x, float y, float vx, float vy, int n)
    {
        for (int i = 0; i < n; i++)
            AddBit(x + Rnd(-4, 4) * _scale, y, vx * Rnd(0.2f, 0.6f) + Rnd(-50, 50) * _scale, vy * Rnd(0.2f, 0.5f) - Rnd(40, 140) * _scale,
                Rnd(1.6f, 3f) * _scale, Rnd(0.5f, 1.1f), DotTint);
    }

    private void StepBits(float dt)
    {
        var g = (Kind == EffectKind.Rain ? 1400 : 520) * _scale;
        for (int i = 0; i < BitsCount; i++)
        {
            ref var b = ref Bits[i];
            var prevY = b.Y;
            b.Vy += g * dt;
            b.Vx *= MathF.Exp(-dt * 1.2f);
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.Life -= dt;
            var alive = b.Life > 0 && b.Y < Height + 20;
            if (b.Tint == LumpTint && alive && b.Vy > 0)
            {
                var drift = DriftBelow(b.X, prevY, b.Y, b.Through);
                if (drift is not null)
                {
                    if (_s.Settle) drift.Add(b.X, b.RestDx);
                    if (b.Size > 4 * _scale) Powder(b.X, drift.SurfaceAt(b.X), b.Vx, 0, 3);
                    alive = false;
                }
            }
            else if (b.Tint == DotTint) b.Alpha = Math.Max(0, b.Alpha * (b.Life > 0.25f ? 1 : b.Life / 0.25f));
            if (!alive)
            {
                Bits[i] = Bits[--BitsCount];
                Bits[i].Version = ++_versions;
                i--;
            }
        }
    }

    private Drift? DriftBelow(float x, float y0, float y1, long skip)
    {
        for (int k = 0; k < _obstacles.Length; k++)
        {
            var o = _obstacles[k];
            if (o.Id == skip || !Lands(o) || !_drifts.TryGetValue(o.Id, out var d) || !d.Covers(x)) continue;
            var s = d.SurfaceAt(x);
            if (y0 <= s && y1 >= s && !Occluded(k, x, o.Y - 1)) return d;
        }
        if (_s.LandOnGround && _drifts.TryGetValue(0, out var ground) && y1 >= ground.SurfaceAt(x) && x >= 0 && x < Width) return ground;
        return null;
    }


    private void Play(float dt)
    {
        var speed = MathF.Sqrt(_cursorVx * _cursorVx + _cursorVy * _cursorVy);
        if (speed < 40 * _scale) return;
        var reach = 34 * _scale;
        var reach2 = reach * reach;
        for (int i = 0; i < Count; i++)
        {
            ref var p = ref Items[i];
            if (p.State != ParticleState.Falling) continue;
            float dx = p.X - _cursorX, dy = p.Y - _cursorY;
            var d2 = dx * dx + dy * dy;
            if (d2 > reach2) continue;
            var k = 1 - MathF.Sqrt(d2) / reach;
            p.Vx += (_cursorVx * 0.35f + dx * 6) * k * dt * 8;
            p.Vy += (_cursorVy * 0.35f + dy * 6) * k * dt * 8;
        }
        for (int i = 0; i < RestCount; i++)
        {
            ref var p = ref Rest[i];
            if (p.Hidden) continue;
            float dx = p.X - _cursorX, dy = p.Y - _cursorY;
            if (dx * dx + dy * dy > reach2) continue;
            Launch(ref p, _cursorVx * Rnd(0.3f, 0.6f) + dx * 4, Math.Min(0, _cursorVy * 0.4f) - Rnd(60, 160) * _scale);
            RemoveRest(ref i);
        }
        if (!Snow) return;
        foreach (var d in _drifts.Values)
        {
            if (_cursorX < d.X - reach || _cursorX > d.X + d.W + reach) continue;
            if (d.Id != 0)
            {
                var k = IndexOf(d.Id);
                if (k < 0 || Occluded(k, _cursorX, d.Y - 1)) continue;
            }
            var dug = d.Dig(_cursorX, _cursorY, reach * 0.5f, Math.Min(1, dt * 10));
            if (dug <= 0) continue;
            _powderCarry += dug;
            var grain = 2.5f * _scale;
            var n = Math.Min(6, (int)(_powderCarry / (grain * grain * 3)));
            if (n > 0)
            {
                _powderCarry = 0;
                Powder(_cursorX, d.SurfaceAt(_cursorX), _cursorVx, Math.Min(0, _cursorVy), n);
            }
        }
    }

    private float _powderCarry;
}
