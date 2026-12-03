using Godot;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Runtime.Intrinsics.X86;
using Vector2 = Godot.Vector2;
using Vector3 = Godot.Vector3;

public partial class TerrainChunk : Node3D
{
    PolygonMeshTool meshTool = new();
    
    [Export] ShaderMaterial material;
    [Export] MeshInstance3D meshInst;
    [Export] FastNoiseLite noise;
    [Export] FastNoiseLite cell_value_noise;
   
    public int SubdivideLevels = 1;
    
    public int terrainDepth = 5;

    public float RoundingDistance = 1.5f;
    public float RoundingToleranceDegrees = 8;
    public float TargetSubdivideArea {get; set;} = 1;

    float maxHeight = 0f;
    float platWidth = 0f;
    Vector2 maxUV = new();
    Vector3 meshCenter = new Vector3();
    float baseWidthIncrease = 2f;
    
    Dictionary<float, float> NoiseCellValueDistortionMap = new();

    
    
    // set 
    public override void _Ready()
    {
        base._Ready();
        
    }


    public void SetPolygon(NormalPoly poly)
    {

        var width = poly.Rect.Size.X;
        var height = poly.Rect.Size.Y;  
        maxHeight = height;
        platWidth = width;

        var points2d = new List<Vector2>()
        {
            new(0,0),
            new(width,0),
            new(width,terrainDepth),
            new(0,terrainDepth)
        };

        var rounded = GeometryUtils.RoundPolygon([.. points2d], RoundingDistance, RoundingToleranceDegrees);
        var accumPos2d = new Vector2();
        var points3d_bottom = new List<Vector3>();
        var points3d_top = new List<Vector3>();
        for (int i = 0; i < rounded.Length; i++)
        {
            var p = rounded[i];
            accumPos2d += p;
            points3d_bottom.Add(new Vector3(p.X, 0, p.Y));
            points3d_top.Add(new Vector3(p.X, height, p.Y));
        }
        
        // only works for getting center because top face has square-like symmetry 
        var center2d = accumPos2d / rounded.Length; 
        var center3d = new Vector3(center2d.X, height/2, center2d.Y);
        meshCenter = center3d;


        var botFaces = FacesFromPointList(points3d_bottom);
        var topFaces = FacesFromPointList(points3d_top);
        
        //first of either face list has normal pointing up, the second is twin facing down
        //run connection between opposite normal faces to make produce the shape
        var topEdges = topFaces[0].EdgeList.ToList();
        var botEdges = botFaces[1].EdgeList.ToList();
        
        var center = botFaces[0].WeightedCenter;
        

        

       
        // reverse and shift edge lists to connect edges starts-to-ends
        var firstTop = topEdges[0];
        topEdges.RemoveAt(0);
        topEdges.Add(firstTop);
        botEdges.Reverse();
        
        for (int i = 0; i < botEdges.Count; i++)
        {
            var botEdge = botEdges[i];
            var topEdge = topEdges[i];
            meshTool.ConnectEdges(botEdge, topEdge);
        }
        meshTool.ResolveFaces();

        meshTool.SubdivideMesh(TargetSubdivideArea);

        // collect subdivided edges 
        
        Dictionary<PolyVertex, Vector2> noiseCoordsMap = new();

        var subTopEdges = topEdges.SelectMany(e => e.GetChildEdgesRecursive());
        var accumPerimeter = 0f;
        Dictionary<PolyVertex, float> topVertPerimMap = new();
        
        foreach (var edge in subTopEdges)
        {
            accumPerimeter += edge.GetLen();
            topVertPerimMap[edge.EndVert] = accumPerimeter;

            // make one noise check per meter to find cells and assign heights
            
            
            var curCell = 0f;
            var widthAdd = 0f;
            var widthAddPerCell = (float)GD.RandRange(0.1, 0.15);

            for (int i = 0; i < height; i++)
            {
                var noiseCoords = new Vector2(accumPerimeter, (height - i) );
                var cellVal = cell_value_noise.GetNoise2Dv(noiseCoords);
                if (curCell != cellVal)
                {
                    widthAdd += (float)GD.RandRange(0.3, 0.5);
                    curCell = cellVal;
                    NoiseCellValueDistortionMap[curCell] = widthAdd;
                }
                
            }            
        }

        maxUV = new Vector2(accumPerimeter, maxHeight);
        
        var topVerts = topVertPerimMap.Keys.ToList();
        var allVerts = meshTool.GetVertices();

        for (int i = 0; i < allVerts.Count; i++)
        {
            var vert = allVerts[i];
            var vec2 = new Vector2(vert.Position.X, vert.Position.Z);
            var closestDist = float.MaxValue;
            var closestVert = topVerts[0];
            for (int j = 0; j < topVerts.Count; j++)
            {
                var topVert = topVerts[j];
                var topVec2 = new Vector2(topVert.Position.X, topVert.Position.Z);
                var dist2 = topVec2.DistanceSquaredTo(vec2);
                if (dist2 < closestDist)
                {
                    closestDist = dist2;
                    closestVert = topVert;
                }
            }

            var perim = topVertPerimMap[closestVert];
            var noiseCords = new Vector2(perim, vert.Position.Y);
            var relativeCenter = new Vector3(center3d.X, vert.Position.Y, center3d.Z);
            
            ApplyNoise(vert, noiseCords, relativeCenter);
        }

        var mesh = meshTool.GetMesh();
        meshInst.Mesh = mesh;
        meshInst.MaterialOverride = material;

        // TestAreaAndCenter();

     
    }

    private void ApplyNoise(PolyVertex vert, Vector2 noiseCords, Vector3 relativeCenter)
    {
        const float widthIncreaseRate = 0.15f;
        float heightDiffFromPlat = maxHeight - vert.Position.Y;
        float widthAdd = widthIncreaseRate * heightDiffFromPlat;

        float noiseHeightMult = 0.5f;

        var normal = (vert.Position - relativeCenter).Normalized();
        // var newPos = vert.Position + (normal * widthAdd);
        
        // var noiseVal = noise.GetNoise2D(noiseCords.X, noiseCords.Y * noiseHeightMult);
        // noiseVal = noise.GetNoise3Dv(ToGlobal(vert.Position));

        var noiseCell = cell_value_noise.GetNoise2Dv(noiseCords );
        if (NoiseCellValueDistortionMap.TryGetValue(noiseCell, out float value))
        {
            vert.Position += normal * value;
        }
        
        // noiseVal = (noiseVal + 1) / 2;
        // vert.Position += normal * ( widthAdd + noiseVal) ;
        // vert.Color = new Godot.Color(noiseVal, noiseVal, noiseVal, 1);
    }


    public void TestAreaAndCenter()
    {
        var faces = meshTool.GetFaces();
        foreach (var face in faces )
        {
            var pos = face.WeightedCenter;
            var area = face.Area;
            var sphere = new SphereMesh();
            sphere.Radius = area / 100;
            sphere.Height = sphere.Radius * 2; 
            var inst = new MeshInstance3D
            {
                Mesh = sphere,
                Position = pos
            };
            AddChild(inst);

        }
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="points"></param>
    /// <returns> HalfEdge used to initialize the face</returns>
    HalfEdge ConnectPointsAsEdges(List<Vector3> points)
    {

        var initEdge = meshTool.GetStandaloneEdge(points[0], points[1]);
        var lastEdge = initEdge;
        
        for (int i = 2; i < points.Count; i++)
        {
            var nextP = points[i];
            lastEdge = meshTool.CreateNextEdge(lastEdge, nextP);
        }

        meshTool.ConnectEdges(lastEdge, initEdge);

        Debug.Assert(lastEdge.NextEdge == initEdge.PrevEdge);
        Debug.Assert(initEdge.TwinEdge.NextEdge == lastEdge.TwinEdge.PrevEdge);
        
        return initEdge;
    }



}
