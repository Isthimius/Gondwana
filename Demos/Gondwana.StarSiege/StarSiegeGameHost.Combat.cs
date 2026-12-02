using System.Numerics;
using Gondwana.Drawing.Sprites;
using SkiaSharp;

namespace Gondwana.Demos.StarSiege;

internal sealed partial class StarSiegeGameHost
{
    private void UpdateWaves(float dt)
    {
        if (_wave > WaveCount)
            return;

        _waveTime += dt;

        if (_waveTime < 0)
            return;

        int count = 8 + _wave * 2;
        float interval = _wave == 5 ? 0.34f : 0.55f;

        if (_spawned < count && _waveTime >= _spawned * interval)
        {
            SpawnEnemy(_spawned);
            _spawned++;
        }

        if (_spawned != count || _enemies.Count != 0)
            return;

        _wave++;
        _spawned = 0;
        _waveTime = -2;

        if (_wave > WaveCount)
            SpawnBoss();
    }

    private void SpawnEnemy(int index)
    {
        int kind = _wave switch
        {
            1 => 1,
            2 => 2,
            3 => index % 2 == 0 ? 1 : 3,
            4 => index % 3 == 0 ? 3 : 2,
            _ => 1 + index % 3
        };
        float x = 90 + (index % 7) * 90;

        if (_wave == 2 || _wave == 4)
            x = index % 2 == 0 ? 125 : Width - 125;

        var position = new Vector2(x, -45);
        Sprite sprite = CreateSprite(kind, position, kind == 3 ? 58 : 44, 30);
        _enemies.Add(new Enemy(sprite, position, kind, kind == 3 ? 5 : kind));
    }

    private void UpdateEnemies(float dt)
    {
        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            Enemy enemy = _enemies[i];
            enemy.Age += dt;
            float t = enemy.Age;
            float amplitude = enemy.Kind == 2 ? 100 : 45;
            float descent = enemy.Kind == 3 ? 78 : 115 + _wave * 12;
            float x = enemy.Origin.X + MathF.Sin(t * (enemy.Kind == 2 ? 2.4f : 1.45f)) * amplitude;

            if (_wave == 4)
                x += MathF.Sin(t * 0.8f) * 95 * (enemy.Origin.X < Width / 2 ? 1 : -1);

            enemy.Position = new Vector2(Math.Clamp(x, 30, Width - 30), enemy.Origin.Y + t * descent);
            Place(enemy.Sprite, enemy.Position);
            enemy.FireTimer -= dt;

            if (enemy.FireTimer <= 0 && enemy.Position.Y > 100 && enemy.Position.Y < Height - 110)
            {
                enemy.FireTimer = enemy.Kind == 3 ? 1.5f : 2.25f;
                Vector2 aim = AimAtPlayer(enemy.Position, 200 + _wave * 13);
                Fire(enemy.Position, aim, false);

                if (enemy.Kind == 3)
                {
                    Fire(enemy.Position, Rotate(aim, 0.25f), false);
                    Fire(enemy.Position, Rotate(aim, -0.25f), false);
                }
            }

            if (Touches(enemy.Position, enemy.Radius, _playerPosition, 15))
            {
                HitPlayer();

                if (_phase == Phase.Defeat)
                    return;

                DestroyEnemy(i, false);
            }
            else if (enemy.Position.Y > Height + 50)
            {
                RemoveSprite(enemy.Sprite);
                _enemies.RemoveAt(i);
            }
        }
    }

    private void DestroyEnemy(int index, bool awardScore)
    {
        Enemy enemy = _enemies[index];
        Explode(enemy.Position, false);
        RemoveSprite(enemy.Sprite);
        _enemies.RemoveAt(index);

        if (awardScore)
            _score += 100 * enemy.Kind;
    }

    private void SpawnBoss()
    {
        _bossPosition = new Vector2(Width / 2f, -145);
        _bossTime = 0;
        _bossFire = 2.5f;
        _boss = new CompositeSprite();
        AddBossPart(6, Vector2.Zero, 56, 136, 50, true);
        AddBossPart(7, new Vector2(-104, 21), 24, 80, 31, false);
        AddBossPart(7, new Vector2(104, 21), 24, 80, 31, false);
        AddBossPart(8, new Vector2(-170, -22), 18, 92, 34, false);
        AddBossPart(8, new Vector2(170, -22), 18, 92, 34, false);
    }

    private void AddBossPart(int frame, Vector2 offset, int health, int size, float radius, bool core)
    {
        Sprite sprite = CreateSprite(frame, _bossPosition + offset, size, core ? 36 : 35);
        _boss!.Add(sprite);
        _bossParts.Add(new BossPart(sprite, offset, health, radius, core));
    }

    private void UpdateBoss(float dt)
    {
        if (_boss is null || _bossParts.Count == 0)
            return;

        _bossTime += dt;
        bool exposed = _bossParts.Count == 1;
        float entry = Math.Min(_bossTime / 3f, 1);
        var target = new Vector2(
            Width / 2f + MathF.Sin(_bossTime * (exposed ? 1.25f : 0.75f)) * 138 * entry,
            -145 + 350 * entry + MathF.Sin(_bossTime * 1.15f) * 27 * entry);

        // CompositeSprite uses grid-space translation. Child offsets and damage state
        // remain intact even when either side of the ship has been destroyed.
        _boss.Translate((target - _bossPosition) / TileSize);
        _bossPosition = target;
        _bossFire -= dt;

        if (_bossTime > 3 && _bossFire <= 0)
        {
            _bossFire = exposed ? 0.52f : 0.95f;

            foreach (BossPart part in _bossParts)
            {
                if (part.Core && !exposed)
                    continue;

                Vector2 origin = _bossPosition + part.Offset + new Vector2(0, part.Radius / 2);
                Vector2 aim = AimAtPlayer(origin, exposed ? 275 : 225);
                Fire(origin, aim, false);
                Fire(origin, Rotate(aim, -0.28f), false);
                Fire(origin, Rotate(aim, 0.28f), false);

                if (exposed)
                {
                    Fire(origin, Rotate(aim, -0.56f), false);
                    Fire(origin, Rotate(aim, 0.56f), false);
                }
            }
        }

        foreach (BossPart part in _bossParts)
        {
            if (Touches(_bossPosition + part.Offset, part.Radius, _playerPosition, 15))
                HitPlayer();
        }
    }

    private void Fire(Vector2 position, Vector2 velocity, bool friendly)
    {
        Sprite sprite = CreateSprite(friendly ? 4 : 5, position, friendly ? 10 : 14, 50);
        _shots.Add(new Shot(sprite, position, velocity, friendly));
    }

    private Vector2 AimAtPlayer(Vector2 origin, float speed)
    {
        Vector2 difference = _playerPosition - origin;
        return difference.LengthSquared() > 0.001f ? Vector2.Normalize(difference) * speed : new Vector2(0, speed);
    }

    private static Vector2 Rotate(Vector2 v, float radians)
        => new(v.X * MathF.Cos(radians) - v.Y * MathF.Sin(radians),
            v.X * MathF.Sin(radians) + v.Y * MathF.Cos(radians));

    private void UpdateShots(float dt)
    {
        if (_phase != Phase.Playing)
            return;

        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            Shot shot = _shots[i];
            shot.Position += shot.Velocity * dt;
            bool expired = shot.Position.X < -20 || shot.Position.X > Width + 20 ||
                shot.Position.Y < -20 || shot.Position.Y > Height + 20;

            if (!expired && shot.Friendly)
                expired = HitEnemyOrBoss(shot.Position);
            else if (!expired && Touches(shot.Position, 6, _playerPosition, 15))
            {
                HitPlayer();
                expired = true;
            }

            if (expired)
            {
                RemoveSprite(shot.Sprite);
                _shots.RemoveAt(i);
            }
            else
            {
                Place(shot.Sprite, shot.Position);
            }

            if (_phase == Phase.Defeat || (_boss is not null && _bossParts.Count == 0))
                return;
        }
    }

    private bool HitEnemyOrBoss(Vector2 position)
    {
        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            Enemy enemy = _enemies[i];

            if (!Touches(position, 5, enemy.Position, enemy.Radius))
                continue;

            enemy.Health--;
            Burst(position, SKColors.Gold, 7, 75, 0.25f, 4);

            if (enemy.Health == 0)
                DestroyEnemy(i, true);

            return true;
        }

        // Outer modules are tested first. The central reactor is shielded until
        // all four independently damageable modules have been removed.
        for (int i = _bossParts.Count - 1; i >= 0; i--)
        {
            BossPart part = _bossParts[i];

            if (!Touches(position, 5, _bossPosition + part.Offset, part.Radius))
                continue;

            if (part.Core && _bossParts.Count > 1)
            {
                Burst(position, SKColors.DeepSkyBlue, 12, 95, 0.3f, 5);
                return true;
            }

            part.Health--;
            Burst(position, SKColors.Orange, 9, 90, 0.3f, 4);

            if (part.Health == 0)
            {
                Explode(_bossPosition + part.Offset, true);
                _boss!.Remove(part.Sprite);
                RemoveSprite(part.Sprite);
                _bossParts.RemoveAt(i);
                _score += part.Core ? 1500 : 500;

                if (part.Core)
                {
                    Explode(_bossPosition + new Vector2(-45, 35), true);
                    Explode(_bossPosition + new Vector2(45, -35), true);
                }
            }

            return true;
        }

        return false;
    }

    private void HitPlayer()
    {
        if (_invulnerable > 0 || _phase != Phase.Playing)
            return;

        Explode(_playerPosition, true);
        _lives--;

        if (_lives == 0)
        {
            _player.Visible = false;
            _phase = Phase.Defeat;
            return;
        }

        _invulnerable = 2.0f;
        _playerPosition = new Vector2(Width / 2f, Height - 90);
        Place(_player, _playerPosition);
    }
}
