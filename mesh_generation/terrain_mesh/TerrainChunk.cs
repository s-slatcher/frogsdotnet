using Godot;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

public partial class TerrainChunk : Node3D
{
    PolygonMeshTool meshTool = new();
    
    [Export] ShaderMaterial material;
    [Export] MeshInstance3D meshInst;
   
    public int SubdivideLevels = 1;
    
    public int terrainDepth = 5;

    public float RoundingDistance = 1.5f;
    public float RoundingToleranceDegrees = 8;
    public float TargetSubdivideArea {get; set;} = 1;
    
    // set 
    public override void _Ready()
    {
        base._Ready();
        
    }


    public void SetPolygon(NormalPoly poly)
    {

        var width = poly.Rect.Size.X;
        var height = poly.Rect.Size.Y;  

        var points2d = new List<Vector2>()
        {
            new(0,0),
            new(width,0),
            new(width,terrainDepth),
            new(0,terrainDepth)
        };

        var rounded2d = GeometryUtils.RoundPolygon(points2d.ToArray(), RoundingDistance, RoundingToleranceDegrees);
        
        // get a linked list of points
        IEnumerable<LinkedPoint> enumerator = GeometryUtils.GetPolygonIterator(rounded2d);  
        
        // hash to vertices & get total perimeter
        Dictionary<Vector2, PolyVertex> topVert = new();
        Dictionary<Vector2, PolyVertex> botVert = new();
        Dictionary<(PolyVertex, PolyVertex), (Vector2, Vector2)> uvRangesForEdges = new();
        
        // initialize with new verts so they can be used hashed before given positions
        foreach (var p in rounded2d)
        {
            topVert[p] = new();
            botVert[p] = new();
        }

        var totalPerimeter = 0f;
        foreach (var linkP in enumerator) 
        { 
            var p = linkP.current;
            var pNext = linkP.next;
            topVert[p].Position = new Vector3(p.X, height, p.Y);
            botVert[p].Position = new Vector3(p.X, 0, p.Y);

            // distances between verts same in 2d and 3d
            totalPerimeter+= p.DistanceTo(pNext);
            
            var uvRangeTop = (new Vector2(0, height), new Vector2(totalPerimeter, height));
            var uvRangeBot = (new Vector2(), new Vector2(totalPerimeter, 0));
            var topRange = (topVert[p], topVert[pNext]);
            var botRange = (botVert[p], botVert[pNext]);
            uvRangesForEdges[topRange] = uvRangeTop
        }

        // calc perimeter for UV's

        var perimeterAtVert = new List<float>();
       

        for (int i = 0; i < rounded2d.Count(); i++)
        {
            var curVert = 
            if (i != 0) 
            {
                totalPerimeter += rounded2d[i].DistanceTo(rounded2d[i-1]); 
            }
            perimeterAtVert[i] = totalPerimeter;
        }
        totalPerimeter += rounded2d[^1].DistanceTo(rounded2d[0]);

        


        // generate top face
        meshTool.StartFace(topVerts[0], 0);

        for (int i = 1; i < topVerts.Count; i++)
        {
            var vert = topVerts[i];
            
            var u = perimeterAtVert[i];
            var uvStart = 
            var uvEnd = new Vector2(vert.Position.X, vert.Position.Z);
            meshTool.AddVertToFace(vert, UV);
        }
        var topface = meshTool.FinalizeFace();

        // generate side faces
        for (int i = 0; i < topVerts.Count; i++)
        {
            var nextIdx = i % (topVerts.Count-1);

            var nextVert = topVerts[nextIdx];
            var uv = perimeterAtVert[i];
            var nextUV = perimeterAtVert[nextIdx];


            
        }




        // var botFaces = FacesFromPointList(points3d_bottom.ToList());
        // var topFaces = FacesFromPointList(points3d_top.ToList());
        
        //first of either face list has normal pointing up, the second is twin facing down
        //run connection between opposite normal faces to make produce the shape
        var topEdges = topFaces[0].EdgeList.ToList();
        var botEdges = botFaces[1].EdgeList.ToList();
        
        var center = botFaces[0].WeightedCenter;
        foreach (var edge in topEdges)
        {
            var center2d = new Vector2(center.X, center.Z);
            var vert = edge.EndVert;
            var vertPos2d = new Vector2(vert.Position.X, vert.Position.Z);
            var vec2d = vertPos2d - center2d;
            var ang = float.Atan2(vec2d.Y, vec2d.X);

            vert.UV = new Vector2((ang + float.Pi) / (2*float.Pi), 1f - (vert.Position.Y / height ));

        }
        foreach (var edge in botEdges)
        {
            var center2d = new Vector2(center.X, center.Z);
            var vert = edge.EndVert;
            var vertPos2d = new Vector2(vert.Position.X, vert.Position.Z);
            var vec2d = vertPos2d - center2d;
            var ang = float.Atan2(vec2d.Y, vec2d.X);

            vert.UV = new Vector2((ang + float.Pi) / (2*float.Pi), 1f - (vert.Position.Y / height ));

            
        }

        

       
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
        // resolve only after all connections made t
        

        // should produce two faces -- the front and back of the mesh
        meshTool.SubdivideMesh(TargetSubdivideArea);
        var mesh = meshTool.GetMesh();
        meshInst.Mesh = mesh;
        meshInst.MaterialOverride = material;

        // TestAreaAndCenter();

     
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
