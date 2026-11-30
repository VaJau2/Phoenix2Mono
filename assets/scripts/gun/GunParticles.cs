using Godot;
using Godot.Collections;

public partial class GunParticles : Node3D
{
    private Dictionary materials = new() 
    {
        {"black", GD.Load<Material>("res://assets/materials/weapon/result/black.tres")},
        {"grass", GD.Load<Material>("res://assets/materials/weapon/result/grass.tres")},
        {"dirt", GD.Load<Material>("res://assets/materials/weapon/result/dirt.tres")},
        {"stone", GD.Load<Material>("res://assets/materials/weapon/result/stone.tres")},
        {"blood", GD.Load<Material>("res://assets/materials/weapon/result/blood.tres")},
        {"glass", GD.Load<Material>("res://assets/materials/weapon/result/glass.tres")},
        {"water", GD.Load<Material>("res://assets/materials/weapon/result/water.tres")},
    };

    private GpuParticles3D parts;
    private bool deleteParts;
    private float timerParts = 1.0f;

    private bool deleteSelf;
    private float timerSelf = 100.0f;

    public override void _Process(double delta)
    {
        if (deleteParts)
        {
            if (timerParts > 0)
            {
                timerParts -= (float)delta;
            }
            else
            {
                parts.QueueFree();
                deleteParts = false;
            }
        }
	
        if (deleteSelf)
        {
            if (timerSelf > 0)
            {
                timerSelf -= (float)delta;
            }
            else
            {
                QueueFree();
            }
        }
    }

    public void StartEmitting(Vector3 direction, string materialName, string objName = "")
    {
        parts = GetNode<GpuParticles3D>("Particles");
        parts.ProcessMaterial.Set("direction", direction);
        
        if (!string.IsNullOrEmpty(materialName) && materials.ContainsKey(materialName))
        {
            parts.DrawPass1.SurfaceSetMaterial(0, (Material)materials[materialName]);
            parts.Emitting = true;
        }

        HandleHole(direction, materialName, objName);

        deleteParts = true;
        deleteSelf = true;
    }

    private void HandleHole(Vector3 direction, string materialName, string objName = "")
    {
        var hole = GetNode<Node3D>("hole");

        if (string.IsNullOrEmpty(materialName) || string.IsNullOrEmpty(objName))
        {
            hole.Visible = false;
            return;
        }

        if (materialName != "blood"
            && materialName != "glass"
            && materialName != "black"
            && !objName.Contains("Physical Bone")
            && !objName.Contains("door")
            && !objName.Contains("box"))
        {
            if (direction.Z < 0.9 && direction.Z > -0.9)
            {
                hole.LookAt(hole.GlobalTransform.Origin + direction, Vector3.Back);
            }

            hole.Position += (direction / 15);

            return;
        }
        
        hole.Visible = false;
    }
}