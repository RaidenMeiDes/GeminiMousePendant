using System.Drawing;
using System.Numerics;

namespace GeminiMousePendant.Core;

public enum ParticleKind
{
    GeminiStar,
    Heart,
    SleepZ
}

public struct PixelParticle
{
    public ParticleKind Kind;
    public Vector2 Position;
    public Vector2 Velocity;
    public double Age;
    public double Lifetime;
    public int BaseSize;
    public Color Color;
    public Color HighlightColor;
}

public sealed class ParticleSystem
{
    private readonly List<PixelParticle> _particles = new(96);

    private static readonly Color[] GeminiPalette =
    [
        Color.FromArgb(255, 118, 224, 255), // cyan-sky
        Color.FromArgb(255, 146, 168, 255), // periwinkle
        Color.FromArgb(255, 206, 142, 255), // lavender
        Color.FromArgb(255, 255, 156, 226), // sakura pink
        Color.FromArgb(255, 255, 228, 122), // star gold
    ];

    public IReadOnlyList<PixelParticle> Particles => _particles;

    public void EmitStarBurst(Vector2 origin, double intensity)
    {
        int count = Math.Clamp((int)Math.Round(7 * intensity), 3, 18);
        for (int i = 0; i < count; i++)
        {
            double angle = (Math.PI * 2.0 * i / count) + (Random.Shared.NextDouble() - 0.5) * 0.45;
            float speed = (float)(75.0 + Random.Shared.NextDouble() * 125.0);
            Color c = GeminiPalette[Random.Shared.Next(GeminiPalette.Length)];

            _particles.Add(new PixelParticle
            {
                Kind = ParticleKind.GeminiStar,
                Position = origin + new Vector2((float)(Random.Shared.NextDouble() - 0.5) * 18f, (float)(Random.Shared.NextDouble() - 0.5) * 18f),
                Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed - 35f),
                Age = 0,
                Lifetime = 0.42 + Random.Shared.NextDouble() * 0.28,
                BaseSize = Random.Shared.Next(2, 4), // pixel unit size
                Color = c,
                HighlightColor = Color.White
            });
        }
        TrimExcess();
    }

    public void EmitTrailStar(Vector2 origin, Vector2 sourceVelocity, double intensity)
    {
        int count = intensity >= 1.3 ? 2 : 1;
        for (int i = 0; i < count; i++)
        {
            Color c = GeminiPalette[Random.Shared.Next(GeminiPalette.Length)];
            _particles.Add(new PixelParticle
            {
                Kind = ParticleKind.GeminiStar,
                Position = origin + new Vector2((float)(Random.Shared.NextDouble() - 0.5) * 26f, (float)(Random.Shared.NextDouble() - 0.5) * 26f),
                Velocity = -sourceVelocity * 0.08f + new Vector2((float)(Random.Shared.NextDouble() - 0.5) * 45f, -20f),
                Age = 0,
                Lifetime = 0.36 + Random.Shared.NextDouble() * 0.22,
                BaseSize = Random.Shared.Next(1, 3),
                Color = c,
                HighlightColor = Color.White
            });
        }
        TrimExcess();
    }

    public void EmitPetHearts(Vector2 headPos, double intensity)
    {
        int count = Math.Clamp((int)Math.Round(4 * intensity), 2, 8);
        for (int i = 0; i < count; i++)
        {
            bool isHeart = i % 2 == 0;
            _particles.Add(new PixelParticle
            {
                Kind = isHeart ? ParticleKind.Heart : ParticleKind.GeminiStar,
                Position = headPos + new Vector2((float)(Random.Shared.NextDouble() - 0.5) * 32f, -4f),
                Velocity = new Vector2((float)(Random.Shared.NextDouble() - 0.5) * 55f, -(55f + (float)Random.Shared.NextDouble() * 55f)),
                Age = 0,
                Lifetime = 0.65 + Random.Shared.NextDouble() * 0.30,
                BaseSize = 2,
                Color = isHeart ? Color.FromArgb(255, 255, 114, 178) : GeminiPalette[Random.Shared.Next(GeminiPalette.Length)],
                HighlightColor = Color.FromArgb(255, 255, 224, 240)
            });
        }
        TrimExcess();
    }

    public void EmitSleepZzz(Vector2 headPos)
    {
        _particles.Add(new PixelParticle
        {
            Kind = ParticleKind.SleepZ,
            Position = headPos,
            Velocity = new Vector2(18f, -30f),
            Age = 0,
            Lifetime = 1.65,
            BaseSize = 2,
            Color = Color.FromArgb(255, 178, 198, 255),
            HighlightColor = Color.FromArgb(255, 42, 34, 78)
        });
        TrimExcess();
    }

    public void Update(double dt)
    {
        dt = Math.Clamp(dt, 0.0005, 0.05);
        float dtF = (float)dt;
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.Position += p.Velocity * dtF;
            if (p.Kind == ParticleKind.GeminiStar)
            {
                p.Velocity *= (float)Math.Exp(-dt * 3.2);
                p.Velocity.Y += 90f * dtF;
            }
            else if (p.Kind == ParticleKind.Heart)
            {
                p.Velocity.X *= (float)Math.Exp(-dt * 2.5);
            }
            else if (p.Kind == ParticleKind.SleepZ)
            {
                p.Position.X += (float)(Math.Sin(p.Age * 4.5) * 14.0 * dt);
            }

            _particles[i] = p;
        }
    }

    public void Clear() => _particles.Clear();

    private void TrimExcess()
    {
        if (_particles.Count > 90)
        {
            _particles.RemoveRange(0, _particles.Count - 90);
        }
    }
}
