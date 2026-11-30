using Godot;

public partial class Bullet : Area3D
{
    [Export] public float speed;
    public int Damage;
    public float Timer;
    public Character Shooter;
    
    private PackedScene gunParticlesPrefab;
    private Node particlesParent;

    //луч для сигнала Area3D начинается позади пули, но не дальше точки вылета
    private const float MaxRayBack = 4f;
    private const float RayAhead = 1f;
    private float traveled;
    private bool hit;
    
    public override void _Ready()
    {
        gunParticlesPrefab = GD.Load<PackedScene>("res://objects/guns/gunParticles.tscn");
        particlesParent = GetNode("/root/Main/Scene");
    }

    public override void _Process(double delta)
    {
        if (hit) return;

        //шаг пули больше физического кадра: проверяем путь лучом, иначе она уходит в стену или сквозь неё
        var step = -GlobalBasis.Z.Normalized() * speed;
        var result = CastRay(GlobalPosition, GlobalPosition + step);
        if (result.Count > 0)
        {
            Hit
            (
                result["collider"].AsGodotObject() as Node3D,
                result["shape"].AsInt32(),
                result["position"].AsVector3(),
                result["normal"].AsVector3()
            );
            return;
        }

        Translate(Vector3.Forward * speed);
        traveled += speed;

        if (Timer > 0)
        {
            Timer -= (float)delta;
        }
        else
        {
            QueueFree();
        }
    }
    
    public void _on_plasma_body_shape_entered(int bodyId, Node body, int bodyShape, int areaShape)
    {
        if (body == Shooter || hit)
        {
            return;
        }

        var victim = body as Node3D;
        var (point, normal) = GetHitPointAndNormal(victim);
        Hit(victim, bodyShape, point, normal);
    }
    
    private void Hit(Node3D victim, int shapeId, Vector3 point, Vector3 normal)
    {
        if (hit) return;
        hit = true;

        if (victim != null)
        {
            HandleVictim(victim, shapeId);
            SpawnParticles(victim, point, normal);
        }

        QueueFree();
    }

    private void HandleVictim(Node3D victim, int shapeID = 0)
    {
        switch (victim)
        {
            case Character character:
            {
                character.CheckShotgunShot(false);
                Shooter.MakeDamage(character, shapeID);
                if (Shooter is Player)
                {
                    Global.Get().player.Weapons.ShowCrossHitted(shapeID != 0);
                }

                break;
            }
            
            case PhysicalBone3D bone:
            {
                //снаряд толкает труп по направлению полёта
                PlayerRagdollPusher.PushByShot(bone, GlobalPosition, -GlobalBasis.Z, false);
                break;
            }
            
            case StaticBody3D { PhysicsMaterialOverride: null }:
                return;
            
            case StaticBody3D body:
            {
                if (body is BreakableObject obj)
                {
                    obj.Brake(Damage);
                }

                break;
            }
        }
    }
    
    private void SpawnParticles(Node3D victim, Vector3 point, Vector3 normal)
    {
        var gunParticles = (GunParticles)gunParticlesPrefab.Instantiate();
        particlesParent.AddChild(gunParticles);
        gunParticles.GlobalTransform = Global.SetNewOrigin(gunParticles.GlobalTransform, point);

        var matName = PlayerWeapons.GetVictimMaterial(victim);

        gunParticles.StartEmitting
        (
            normal,
            matName,
            victim.Name
        );
    }

    //точка и нормаль попадания по сигналу Area3D (задел краем): пускаем луч вдоль траектории
    private (Vector3 point, Vector3 normal) GetHitPointAndNormal(Node3D victim)
    {
        var forward = -GlobalBasis.Z.Normalized();
        var result = CastRay
        (
            GlobalPosition - forward * Mathf.Min(traveled, MaxRayBack),
            GlobalPosition + forward * RayAhead
        );

        if (result.Count > 0 && result["collider"].AsGodotObject() == victim)
        {
            return (result["position"].AsVector3(), result["normal"].AsVector3());
        }

        //луч не нашёл поверхность — частицы летят назад, к стрелку
        return (GlobalPosition, -forward);
    }
    
    private Godot.Collections.Dictionary CastRay(Vector3 from, Vector3 to)
    {
        var query = PhysicsRayQueryParameters3D.Create(from, to, CollisionMask);
        if (Shooter != null)
        {
            query.Exclude = new Godot.Collections.Array<Rid> { Shooter.GetRid() };
        }

        return GetWorld3D().DirectSpaceState.IntersectRay(query);
    }
}
