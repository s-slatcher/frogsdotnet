using Akeldov.Math.Spatial2D.Sampling.Point.PoissonDisk;
using Godot;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

public partial class DelauneyPerformanceTest : Node2D
{
    [Export] public Polygon2D PolyNode;
    [Export] public MeshInstance2D MeshNode;
    RandomNumberGenerator rng = new();
    public override void _Ready()
    {
        base._Ready();
        BruteForceDeluaney();

        // purpose of test: build a grid of points to turn into a mesh, and test performance in different methods
        // starting with the polygon on PolyNode, find the rectangle that surrounds it, and just build tri by tri, directly adding to a meshArray with per face tris and random colors
        // this should be very fast, even though it will have more tri's than the following:


    }

    // public void InternalGridWithOuterDelauney();

    public void BruteForceDeluaney()
    {
       
        var polygon = PolyNode.Polygon;
        var rect = GeometryUtils.RectFromPolygon(polygon);
        var gridSize = rect.Size;
        var cellSize = new Vector2(6,6);
        var totalCells = gridSize / cellSize;
        var pointCloud = polygon.ToList();
         
        for (int x = 0; x < totalCells.X; x++)
        {
            for (int y = 0; y < totalCells.Y; y++)
            {
                var pos = new Vector2(x , y) * cellSize + rect.Position;
                if (Geometry2D.IsPointInPolygon(pos, polygon)) pointCloud.Add(pos);
            }
            
        }
        var time = Time.GetTicksMsec();
        var tris = Geometry2D.TriangulatePolygon(polygon.ToArray()).Chunk(3);

        foreach (var triList in tris)
        {
            var polyNode = new Polygon2D();
            polyNode.Polygon =
            [
              polygon[triList[0]],
              polygon[triList[1]],
              polygon[triList[2]]  
            ];
            polyNode.SelfModulate = getRandColor(triList[0]);
            AddChild(polyNode);
        }

        

    }

    public Color getRandColor(int seed)
    {
        // rng.Seed = (uint)seed;
        // rng.State = 0;
        var color = new Godot.Color(rng.Randf(), rng.Randf(), rng.Randf(), 1);
        return color;
    }

    
}
