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
using Akeldov.Math.Spatial2D;
using Akeldov.Math.Spatial2D.Sampling.Point.PoissonDisk;
using Akeldov.Math.Spatial2D.Sampling.Point.UniformRandom;
using VertexFragment;

public partial class VoronoiMesh : Node3D
{
    
    [Export] ShaderMaterial material;
    [Export] MeshInstance3D meshInst;

    [Export] public float Width = 50;
    [Export] public float Height = 30;
    [Export] public Vector3 Size = new Vector3(10, 40, 8);
    [Export] public float AvgSiteDensity = 0.3f; // sites per meter squared
    [Export] public float MaxSiteRandomness = 0.3f;
    [Export] public float VoronoiHeightCuttoff = 3;
    [Export] public float SkipSeedChance = 0.2f;
    [Export] public float shrinkPercentage = 0.3f;
    [Export] public int seed = 10;
    [Export] public Curve SiteDensityCurve;

    public Random rng;

    Dictionary<(int, int), HalfEdge> vorPointToEdge = new();

    Dictionary<VoronoiSite, Face> SiteToFaceMap = new(); 

    HashSet<HalfEdge> BorderEdges = new();

    PolygonMeshTool polyTool = new();

    [Export] Curve2D MeshWrapCurve;
    Curve3D MeshWrapCurve3D;

    HalfEdge TopLeftEdge;
    HalfEdge TopRightEdge;
    public override void _Ready()
    {
        rng = new(seed);
        float time = Time.GetTicksMsec();

        Build();
        GD.PrintS("total time:", Time.GetTicksMsec() - time);
    }

    
    private float GetPoissonRadius(float x, float y)
    {
        var curveRad = SiteDensityCurve.SampleBaked(y / (Size.Y));
        // return 2;
        // return y < Height / 2f ? 1f : 5f;
       
        return curveRad ;
    }

    public List<Vector2> GeneratePointField()
    {
        
        var time = Time.GetTicksMsec();
        var width = MeshWrapCurve.GetBakedLength();

        var pointGen = new VariablePoissonSampler2D(rng, width, Size.Y - VoronoiHeightCuttoff, 30);
        
        pointGen.Generate(GetPoissonRadius, 0.1f, 10f );
        var samples = pointGen.Samples.Select(p => new Vector2(float.Clamp(p.X, 0.1f, width-0.1f), float.Clamp(p.Y + VoronoiHeightCuttoff, 0.1f, Size.Y-0.1f )));
        
        GD.PrintS(samples.Count(),"samples genned in",Time.GetTicksMsec() - time,"ms" );
        return samples.ToList();
        
    }

    public void RotateFaceToCurve(Face face)
    {
        // refactor -- start by converting 2d curve to 3d
        
        var curveLen = MeshWrapCurve.GetBakedLength();
        var faceCen = face.WeightedCenter;
        var curveSample = MeshWrapCurve.SampleBakedWithRotation(curveLen - faceCen.X);
        var pos2d = curveSample.Origin;
        var norm2d = curveSample.Y.Normalized();
        var norm3d = -1 * new Vector3(norm2d.X, 0, norm2d.Y);
        var pos3d = new Vector3(pos2d.X, faceCen.Y, pos2d.Y);
        var quat = new Quaternion(face.Normal, norm3d).Normalized();
        var rotation = new Basis(quat);

        foreach (var vert in face.GetVerts())
        {
           vert.Position = rotation * (vert.Position - face.WeightedCenter) + pos3d; 
        }


    }

    public void WrapFacetoCurve(Face face)
    {
        
    }

    private void BuildMeshWrappingCurve()
    {
        var poly2d = GeometryUtils.PolygonFromRect(new Rect2(new Vector2(), new Vector2(Size.X, Size.Z)));
        poly2d = GeometryUtils.RotatePolygonIndices(poly2d, -1);
        
        float cornerRadius = Size.Z / 3;
        MeshWrapCurve = GeometryUtils.RoundPolygonAsCurve(poly2d, cornerRadius);

        MeshWrapCurve3D = new Curve3D();
        //convert to 3d
        
        var newCurveStart = 0;
    
        for (int i = 0; i < MeshWrapCurve.PointCount; i++)
        {
            var pos = MeshWrapCurve.GetPointPosition(i);
            GD.Print(pos);
            var pos3d = new Vector3(pos.X, 0, -pos.Y);
            MeshWrapCurve3D.AddPoint(pos3d);
        }

    }
    

    public void Build()
    {
        BuildMeshWrappingCurve();
        
        var time = Time.GetTicksMsec();
        var seeds = GeneratePointField();
        List<VoronoiSite> vorSites = new();
        foreach (var seed in seeds) vorSites.Add( new VoronoiSite(seed.X, seed.Y));
        var vorPlane = new VoronoiPlane(0, 0, MeshWrapCurve.GetBakedLength(), Size.Y);
        vorPlane.SetSites(vorSites);
        vorPlane.Tessellate(BorderEdgeGeneration.MakeBorderEdges);
        var vorPoints = vorPlane.Points;

        GD.PrintS("time to generate", seeds.Count,"site voronoi:", Time.GetTicksMsec() - time,"ms");
        time = Time.GetTicksMsec();

        

        
        foreach(var site in vorSites)
        {
            
            if (site.ClockwisePoints.Count == 0) continue;
            var face = BuildFaceFromSite(site);
            
            RotateFaceToCurve(SiteToFaceMap[site]);
            face.SetAreaAndCenter();
            var center = new Vector3((float)site.Centroid.X, (float)site.Centroid.Y, 0);
            
            var maxExtrude = 6;
            var verts = SiteToFaceMap[site].GetVerts();
            
            var heightScore = 1 - float.Pow(center.Y / Height, 0.5f );            
            var randJitter = rng.NextDouble() * 0.1f;


            foreach (var v in verts)
            {
                v.Position += face.Normal * maxExtrude * heightScore;
                
            }
        }
        GD.PrintS("time to build polytool data from voronoi:",Time.GetTicksMsec() - time,"ms");

        ConnectAllEdges();
        

        // polyTool.RemoveFace(BorderEdges.ToList()[0].Face);

        polyTool.ConnectEdges(TopRightEdge.TwinEdge, TopLeftEdge.TwinEdge, true);
        

        foreach (var face in polyTool.GetFaces())
        {
            face.SetAreaAndCenter();

        }            

        



        // vertex extrusion 
        time = Time.GetTicksMsec();
        // polyTool.SubdivideMesh(0.5f);

        meshInst.Mesh = polyTool.GetMesh();
        meshInst.MaterialOverride = material;
        
        GD.PrintS("time to subdivide and build mesh:", Time.GetTicksMsec() - time,"ms");
    }

    private void IndexEdge(VoronoiPoint vorStart, VoronoiPoint vorEnd, HalfEdge edge)
    {
        vorPointToEdge[(vorStart.GetHashCode(), vorEnd.GetHashCode())] = edge;
        if (vorStart.BorderLocation != PointBorderLocation.NotOnBorder && vorEnd.BorderLocation != PointBorderLocation.NotOnBorder) 
        {
            BorderEdges.Add(edge.TwinEdge);
        }
        
        if (vorStart.BorderLocation == PointBorderLocation.TopLeft) TopLeftEdge = edge;
        if (vorEnd.BorderLocation == PointBorderLocation.TopRight) TopRightEdge = edge;
        
    }

    private void ConnectAllEdges()
    {
        var seenPairs = new HashSet<(int,int)>();
        var pointPairs = vorPointToEdge.Keys.ToList();
        for (int i = 0; i < vorPointToEdge.Count; i++)
        {
            var pointPair = pointPairs[i];
            var edge = vorPointToEdge[pointPair];
            if (!seenPairs.Add(pointPair)) continue;
             
            int hashA = pointPair.Item1;
            int hashB = pointPair.Item2;  

            if (vorPointToEdge.TryGetValue((hashB, hashA) , out HalfEdge matchEdge))
            {
                if (!seenPairs.Add((hashB, hashA))) continue;   
                else ConnectEdges(edge.TwinEdge, matchEdge.TwinEdge);
            }
            
        }
        polyTool.ResolveFaces();
    }


    private void ConnectEdges(HalfEdge edgeA, HalfEdge edgeB)
    {
        polyTool.ConnectEdges(edgeA, edgeB, false);
        polyTool.ConnectEdges(edgeB, edgeA, false);
        polyTool.ConnectEdges(edgeA.NextEdge, edgeA, false);
    }

    private Face BuildFaceFromSite(VoronoiSite site)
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

        return lastEdge.Face;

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


