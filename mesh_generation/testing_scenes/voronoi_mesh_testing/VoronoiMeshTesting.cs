using Godot;
using System;

public partial class VoronoiMeshTesting : Node3D
{

    [Export] PackedScene VoronoiMeshScene;

    public override void _Ready()
    {
        var scene = (VoronoiMesh)VoronoiMeshScene.Instantiate();
        AddChild(scene);
    }

}
