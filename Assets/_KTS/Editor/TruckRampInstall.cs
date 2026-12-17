using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using HGD;
using KTS;
public static class TruckRampInstall {
const string pf="Assets/_KTS/Prefabs/Truck.prefab", wd="C:/Users/PC/Documents/Codex/2026-12-08/qmf/", asset="Assets/_HGD/Asset/Model/NorthridgeTruck/LoadingRamp.asset";
static Transform Ref(SerializedObject so,string key)=>(Transform)so.FindProperty(key).objectReferenceValue;
[MenuItem("Tools/Manor/Truck inspect")]public static void Inspect(){
var go=PrefabUtility.LoadPrefabContents(pf);
try{
var so=new SerializedObject(go.GetComponent<TruckDelivery>());
var t=Ref(so,"truckModel");
var l=new List<string>();
foreach(var a in t.GetComponentsInChildren<Transform>(true).Where(a=>a==t||a.name.Contains("Cargo")||a.name.Contains("Chassis")||a.name.Contains("Ramp")||a.name.Contains("Deck")))l.Add(a.name+" "+t.InverseTransformPoint(a.position)+" scale "+a.lossyScale+" active "+a.gameObject.activeInHierarchy);
foreach(var k in new[]{"leftCargoDoor","rightCargoDoor"})l.Add(k+" "+Ref(so,k).name+" "+t.InverseTransformPoint(Ref(so,k).position));
var mech=t.GetComponentInChildren<NorthridgeRamp>(true);
if(mech){
var col=(MeshCollider)so.FindProperty("rampCollider").objectReferenceValue;
l.Add("collider "+col.convex+" "+col.sharedMesh.name+" "+col.enabled+" hinge "+(mech.foldSignal==Ref(so,"rampHinge")));
for(int i=0;i<=100;i++){
mech.foldSignal.gameObject.SetActive(i!=0);mech.foldSignal.localRotation=Quaternion.Euler((100-i)*mech.foldDegrees/100,0,0);
mech.SendMessage("LateUpdate");
var pts=mech.extension.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v=>t.InverseTransformPoint(mech.extension.TransformPoint(v))).ToArray();
float y=pts.Min(p=>p.y);
if(y<-.001f||i==0||i==100)l.Add(i+" minY "+y+" rear "+pts.Min(p=>p.z));}
}
File.WriteAllLines(wd+"truck16.txt",l);
}finally{PrefabUtility.UnloadPrefabContents(go);}
}
static Transform Child(Transform p,string name){
var t=new GameObject(name).transform;t.SetParent(p,false);return t;}
static Mesh Build(int part,string name){
var mesh=new Mesh{name=name};
var verts=new List<Vector3>();var tris=Enumerable.Range(0,4).Select(i=>new List<int>()).ToArray();
foreach(var line in File.ReadLines(wd+"ramp16.txt")){
var s=line.Split(' ');if(int.Parse(s[0])!=part)continue;
for(int j=2;j<11;j+=3){
float V(int n)=>float.Parse(s[n],System.Globalization.CultureInfo.InvariantCulture);
tris[int.Parse(s[1])].Add(verts.Count);verts.Add(new Vector3(V(j),V(j+1),V(j+2)));}}
mesh.SetVertices(verts);mesh.subMeshCount=4;for(int i=0;i<4;i++)mesh.SetTriangles(tris[i],i);
mesh.RecalculateNormals();mesh.RecalculateBounds();
mesh.uv=mesh.vertices.Select((p,i)=>new Vector2(p.x,p.z+p.y)).ToArray();
return mesh;}
static Mesh Surface(){
var m=new Mesh{name="Loading slope"};
var v=new List<Vector3>();var ix=new List<int>();
var yz=new[]{new Vector2(1.045f,-2.93f),new Vector2(1.155f,-3.23f),new Vector2(.010f,-6.455f),new Vector2(-.01f,-6.455f),new Vector2(1.058f,-3.23f),new Vector2(1.02f,-2.93f)};
int n=yz.Length;
foreach(int s in new[]{-1,1})foreach(var p in yz)v.Add(new Vector3(s*(p.y<-6?.833f:.90f),p.x,p.y));
for(int j=0;j<n;j++){int k=(j+1)%n;ix.AddRange(new[]{j,k,k+n,j,k+n,j+n});}
for(int j=1;j<n-1;j++)ix.AddRange(new[]{0,j+1,j,n,n+j,n+j+1});
m.SetVertices(v);m.SetTriangles(ix,0);m.RecalculateBounds();return m;}
[MenuItem("Tools/Manor/Install truck ramp")]public static void Install(){
if(File.Exists(asset))throw new Exception("already installed");
var go=PrefabUtility.LoadPrefabContents(pf);
try{
var so=new SerializedObject(go.GetComponent<TruckDelivery>());
var t=Ref(so,"truckModel");if(!t||Ref(so,"rampHinge"))throw new Exception("truck refs changed");
var root=Child(t,"Northridge Loading Ramp");
var link=root.gameObject.AddComponent<NorthridgeRamp>();
link.foldSignal=Child(root,"Ramp Fold Signal");
link.carriage=Child(root,"Ramp_Carriage");link.deck=Child(link.carriage,"Ramp_Hinge");link.extension=Child(link.deck,"Ramp_Extension");
link.foldDegrees=108.627f;
link.PoseRamp(0);
var surface=Surface();AssetDatabase.CreateAsset(surface,asset);
var colors=new[]{"39424B","858F99","ADB6BB","F5B334"};
var mats=new Material[4];
for(int j=0;j<4;j++){
var mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=new[]{"Gunmetal","Galvanized","Treads","Safety ochre"}[j]};
ColorUtility.TryParseHtmlString("#"+colors[j],out var color);mat.SetColor("_BaseColor",color);mat.SetFloat("_Metallic",j==3?.12f:.42f);mat.SetFloat("_Smoothness",.39f);
AssetDatabase.AddObjectToAsset(mat,asset);mats[j]=mat;}
int part=0;foreach(var a in new[]{link.carriage,link.deck,link.extension}){
var mesh=Build(part++,a.name);AssetDatabase.AddObjectToAsset(mesh,asset);
a.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
a.gameObject.AddComponent<MeshRenderer>().sharedMaterials=mats;}
AssetDatabase.SaveAssetIfDirty(surface);
var col=link.foldSignal.gameObject.AddComponent<MeshCollider>();col.convex=true;col.sharedMesh=surface;
so.FindProperty("rampCollider").objectReferenceValue=col;
so.FindProperty("rampHinge").objectReferenceValue=link.foldSignal;
so.FindProperty("rampFoldAngle").floatValue=link.foldDegrees;
so.FindProperty("rampSeconds").floatValue=1.55f;
so.FindProperty("doorOpenAngle").floatValue=112;
so.ApplyModifiedPropertiesWithoutUndo();
PrefabUtility.SaveAsPrefabAsset(go,pf,out var ok);if(!ok)throw new Exception("prefab save");
}finally{PrefabUtility.UnloadPrefabContents(go);}
Inspect();}
}
