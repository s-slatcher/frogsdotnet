using Godot;
using System;

public partial class VoronoiMeshTesting : Node3D
{

    [Export] PackedScene VoronoiMeshScene;

    public override void _Ready()
    {
        var scene = (VoronoiMesh)VoronoiMeshScene.Instantiate();
        AddChild(scene);
        var scene2 = (VoronoiMesh)VoronoiMeshScene.Instantiate();
        scene2.seed = 100;
        scene2.Translate(new Vector3(10,0,0));
        AddChild(scene2);
    }

}
