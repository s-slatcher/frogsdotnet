using Godot;
using System;

public partial class VoronoiMeshTesting : Node3D
{

    [Export] PackedScene VoronoiMeshScene;

    public override void _Ready()
    {
        var scene = (VoronoiMesh)VoronoiMeshScene.Instantiate();
        AddChild(scene);
        scene.Scale = new Vector3(1,-1,1);
        scene.Position = new Vector3(0,-10,0);
    }

}
