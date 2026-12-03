using Godot;
using System;
using SharpVoronoiLib;
using System.Collections.Generic;
using SharpVoronoiLib.Exceptions;
using System.Reflection.Metadata.Ecma335;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Diagnostics.Metrics;

public partial class VoronoiMesh : Node3D
{
    
    [Export] ShaderMaterial material;
    [Export] MeshInstance3D meshInst;

    [Export] public float Width = 50;
    [Export] public float Height = 30;
    [Export] public float AvgSiteDensity = 0.75f; // sites per meter squared
    [Export] public float MaxSiteRandomness = 0.3f;
    [Export] public float SkipSeedChance = 0.2f;
    [Export] public float shrinkPercentage = 0.2f;
    [Export] public uint seed = 0;

    public RandomNumberGenerator rng = new();

    Dictionary<(VoronoiPoint, VoronoiPoint), HalfEdge> vorPointToEdge = new();

    Dictionary<VoronoiSite, Face> SiteToFaceMap = new(); 


    PolygonMeshTool polyTool = new();


    public override void _Ready()
    {
        rng.Seed = seed;
        Build();
    }

    public void Build()
    {
        // produce voronoi seed points in 2d
        var size = new Vector2(Width, Height);
        var seeds = new List<Vector2>();
        var columnsRows = size * AvgSiteDensity;
        var gridSize = new Vector2(1 / AvgSiteDensity, 1 / AvgSiteDensity);
        

        for (int i = 0; i < columnsRows.X; i++)
        {
            for (int j = 0; j < columnsRows.Y; j++)
            {
                var customSkipChance = 0.9f * (1 - Math.Pow(j / Height, 0.5));
                if (rng.Randf() < customSkipChance) continue;  
                var gridCorner = gridSize * new Vector2(i,j);
                var gridCenter = gridCorner + (gridSize/2);
                
                var randMovement = new Vector2
                (
                    (float)rng.Randf() * 2 * MaxSiteRandomness - MaxSiteRandomness,
                    (float)rng.Randf() * 2 * MaxSiteRandomness - MaxSiteRandomness
                );
                
                var seedPos = gridCenter + randMovement;
                seeds.Add(seedPos);
            }

            
        }


        // convert seeds to voronoi diagram
        List<VoronoiSite> vorSites = new();
        foreach (var seed in seeds) vorSites.Add( new VoronoiSite(seed.X, seed.Y));

        var vorPlane = new VoronoiPlane(0, 0, Width, Height);
        vorPlane.SetSites(vorSites);
        vorPlane.Tessellate(BorderEdgeGeneration.MakeBorderEdges);
        var vorPoints = vorPlane.Points;

        
        Dictionary<HalfEdge, (Vector3, Vector3)> twinMatch = new();

        Dictionary<VoronoiPoint, PolyVertex> vorPointToVertex = new();
        PolyVertex GetVorpointAsVertex(VoronoiPoint point)
        {
            if (vorPointToVertex.TryGetValue(point, out var vertex))
            {
                return vertex;
            }
            else
            {
                var pos = new Vector3((float)point.X, (float)point.Y, 0);
                var vert = new PolyVertex(pos);
                vorPointToVertex[point] = vert;
                return vert;
            }

            
        }

        foreach(var site in vorSites)
        {
            BuildFaceFromSite(site);
            var center = new Vector3((float)site.Centroid.X, (float)site.Centroid.Y, 0);
            
            var verts = SiteToFaceMap[site].GetVerts();
            
            var metersFromTop = Height - center.Y;
            var extrudePerMeter = - 0.5f;
            if (metersFromTop > 6) metersFromTop = 6;
            
            foreach (var v in verts)
            {
                v.Position.Z = extrudePerMeter * metersFromTop;
                
            }
        }

        // polyTool.SubdivideMesh(0.5f);

        var siteVertCount = vorSites.SelectMany(site => SiteToFaceMap[site].GetVerts()).Count();
        var toolVertCount = polyTool.GetVertices().Count;
        GD.Print(siteVertCount, "  ",toolVertCount);

        // vertex extrusion 
        

        
        meshInst.Mesh = polyTool.GetMesh();
        meshInst.MaterialOverride = material;
        
    }

    private void IndexEdge(VoronoiPoint vorStart, VoronoiPoint vorEnd, HalfEdge edge)
    {
        vorPointToEdge[(vorStart, vorEnd)] = edge;
        if (vorPointToEdge.TryGetValue((vorEnd, vorStart), out HalfEdge matchEdge))
        {
            ConnectEdges(edge.TwinEdge, matchEdge.TwinEdge);
        }
        
    }

    private void ConnectEdges(HalfEdge edgeA, HalfEdge edgeB)
    {
        polyTool.ConnectEdges(edgeA, edgeB, false);
        polyTool.ConnectEdges(edgeB, edgeA, true);
        foreach (var vert in edgeA.Face.GetVerts()) vert.Color = Godot.Colors.Green;    
    }

    private void BuildFaceFromSite(VoronoiSite site)
    {
        var center = new Vector2((float)site.Centroid.X, (float)site.Centroid.Y);
        var points2d = site.ClockwisePoints.Reverse().ToList();
        var points3d = new List<Vector3>();
        foreach (var p in points2d)
        {
            var shrunkPoint = (new Vector2((float)p.X, (float)p.Y) - center) * (1 - shrinkPercentage) + center;
            points3d.Add(new Vector3(shrunkPoint.X, shrunkPoint.Y, 0));
        }

        var initEdge = polyTool.GetStandaloneEdge(points3d[0], points3d[1]);
        IndexEdge(points2d[0], points2d[1], initEdge);
        var lastEdge = initEdge;

        for (int i = 2; i < points3d.Count; i++)
        {
            var nextP = points3d[i];
            lastEdge = polyTool.CreateNextEdge(lastEdge, nextP);
            IndexEdge(points2d[i-1], points2d[i], lastEdge);
        }

        lastEdge = polyTool.ConnectEdges(lastEdge, initEdge);
        SiteToFaceMap[site] = lastEdge.Face;
        polyTool.RemoveFace(lastEdge.TwinEdge.Face);
        IndexEdge(points2d[^1], points2d[0], lastEdge);



    }

    private void TestMeshAtPoint(Vector3 pos)
    {
        var meshInst = new MeshInstance3D
        {
            Mesh = new SphereMesh
            {
                Height = 0.25f,
                Radius = 0.125f
            },
            Position = pos
        };
        AddChild(meshInst);
        
    }


}
