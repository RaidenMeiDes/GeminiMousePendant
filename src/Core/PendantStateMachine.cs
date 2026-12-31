using System.Numerics;
using GeminiMousePendant.Models;

namespace GeminiMousePendant.Core;

public enum PendantState
{
    Idle,
    MoveLeft,
    MoveRight,
    Click,
    Fling,
    Sleep,
    Pet
}

public sealed class PendantStateMachine
{
    public PendantState CurrentState { get; private set; } = PendantState.Idle;
    public int CurrentFrameIndex { get; private set; }

    private double _stateTimer;
    private double _frameTimer;
    private double _clickHoldTimer;
    private double _flingHoldTimer;
    private double _petHoldTimer;
    private double _moveHoldTimer;
    private PendantState _lastMoveDir = PendantState.MoveRight;

    private double _blinkCountdown = 3.2;
    private double _blinkTimer;

    private double _trailCooldown;
    private double _zzzCooldown;
    private double _petParticleCooldown;

    public void NotifyGlobalClick(Vector2 pendantCenter, PendantConfig config, ParticleSystem particles, PhysicsEngine? physics = null)
    {
        _clickHoldTimer = 0.48;
        physics?.TriggerSquash(0.14);
        if (config.EnableParticles)
        {
            particles.EmitStarBurst(pendantCenter, config.ParticleIntensity);
        }
    }

    public void NotifyPet(Vector2 pendantHeadPos, PendantConfig config, ParticleSystem particles, PhysicsEngine? physics = null)
    {
        _petHoldTimer = 0.95;
        physics?.TriggerSquash(0.17);
        if (config.EnableParticles && _petParticleCooldown <= 0)
        {
            particles.EmitPetHearts(pendantHeadPos, config.ParticleIntensity);
            _petParticleCooldown = 0.22;
        }
    }

    public void NotifyFlingRelease(Vector2 pendantCenter, PendantConfig config, ParticleSystem particles, PhysicsEngine? physics = null)
    {
        _flingHoldTimer = 0.75;
        physics?.TriggerSquash(-0.10);
        if (config.EnableParticles)
        {
            particles.EmitStarBurst(pendantCenter, config.ParticleIntensity * 1.15);
        }
    }

    public void Update(
        double dt,
        PhysicsEngine physics,
        PendantConfig config,
        AssetManager assets,
        ParticleSystem particles,
        Vector2 pendantCenter,
        Vector2 pendantHeadPos)
    {
        dt = Math.Clamp(dt, 0.0005, 0.05);

        _clickHoldTimer = Math.Max(0, _clickHoldTimer - dt);
        _flingHoldTimer = Math.Max(0, _flingHoldTimer - dt);
        _petHoldTimer = Math.Max(0, _petHoldTimer - dt);
        _moveHoldTimer = Math.Max(0, _moveHoldTimer - dt);
        _trailCooldown = Math.Max(0, _trailCooldown - dt);
        _zzzCooldown = Math.Max(0, _zzzCooldown - dt);
        _petParticleCooldown = Math.Max(0, _petParticleCooldown - dt);

        // Detect high-speed fling or violent swing
        bool isFlinging =
            physics.InstantCursorSpeed > config.FlingSpeedThreshold ||
            physics.PendantSpeed > config.FlingSpeedThreshold * 0.85 ||
            Math.Abs(physics.AngularVelocityDeg) > 340.0;

        if (isFlinging && !physics.IsGrabbed)
        {
            _flingHoldTimer = Math.Max(_flingHoldTimer, 0.50);
            if (config.EnableParticles && _trailCooldown <= 0)
            {
                particles.EmitTrailStar(pendantCenter, physics.PendantVelocity, config.ParticleIntensity);
                _trailCooldown = 0.055;
            }
        }

        // Detect directional movement with smooth hysteresis
        float vx = physics.SmoothedCursorVelocity.X;
        if (!physics.IsAltPinned && Math.Abs(vx) > 210f)
        {
            _lastMoveDir = vx < 0 ? PendantState.MoveLeft : PendantState.MoveRight;
            _moveHoldTimer = 0.24;
        }

        // Determine highest-priority target state
        PendantState nextState;
        if (_petHoldTimer > 0)
        {
            nextState = PendantState.Pet;
        }
        else if (_flingHoldTimer > 0)
        {
            nextState = PendantState.Fling;
        }
        else if (_clickHoldTimer > 0)
        {
            nextState = PendantState.Click;
        }
        else if (_moveHoldTimer > 0)
        {
            nextState = _lastMoveDir;
        }
        else if (config.IdleSleepSeconds > 0.5 && physics.TimeSinceCursorMove >= config.IdleSleepSeconds && !physics.IsGrabbed)
        {
            nextState = PendantState.Sleep;
        }
        else
        {
            nextState = PendantState.Idle;
        }

        if (nextState != CurrentState)
        {
            CurrentState = nextState;
            _stateTimer = 0;
            _frameTimer = 0;
            CurrentFrameIndex = 0;
        }
        else
        {
            _stateTimer += dt;
        }

        // Sleep Zzz bubbles
        if (CurrentState == PendantState.Sleep && _zzzCooldown <= 0)
        {
            particles.EmitSleepZzz(pendantHeadPos + new Vector2(12f, -6f));
            _zzzCooldown = 1.35;
        }

        // Advance animation frames
        var frames = assets.GetFrames(CurrentState);
        int count = frames.Count;
        if (count <= 1)
        {
            CurrentFrameIndex = 0;
            return;
        }

        if (CurrentState == PendantState.Idle && count >= 3 && !assets.IsGifState(PendantState.Idle))
        {
            // Special natural idle cadence: alternate leg/tail wag (0 <-> 1) and blink (2) periodically
            _blinkCountdown -= dt;
            if (_blinkTimer > 0)
            {
                _blinkTimer -= dt;
                CurrentFrameIndex = 2;
                return;
            }
            if (_blinkCountdown <= 0)
            {
                _blinkTimer = 0.16;
                _blinkCountdown = 2.6 + Random.Shared.NextDouble() * 2.8;
                CurrentFrameIndex = 2;
                return;
            }

            _frameTimer += dt;
            if (_frameTimer >= 0.42)
            {
                _frameTimer = 0;
                CurrentFrameIndex = CurrentFrameIndex == 0 ? 1 : 0;
            }
            return;
        }

        // Standard frame loop (respecting custom GIF delays if present)
        double defaultInterval = CurrentState switch
        {
            PendantState.Fling => 0.11,
            PendantState.Click => 0.16,
            PendantState.Sleep => 0.65,
            PendantState.MoveLeft or PendantState.MoveRight => 0.22,
            PendantState.Pet => 0.20,
            _ => 0.38
        };

        double frameDuration = frames[CurrentFrameIndex % count].DelaySeconds > 0.01
            ? frames[CurrentFrameIndex % count].DelaySeconds
            : defaultInterval;

        _frameTimer += dt;
        if (_frameTimer >= frameDuration)
        {
            _frameTimer -= frameDuration;
            CurrentFrameIndex = (CurrentFrameIndex + 1) % count;
        }
    }
}
