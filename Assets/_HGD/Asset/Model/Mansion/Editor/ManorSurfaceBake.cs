using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;
public static class ManorSurfaceBake {
 const string dir="Assets/_HGD/Asset/Model/MansionProps/Shaders/Residue/";
 static Mesh Read(Mesh m){
 var copy=new Mesh();using(var d=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(m)){var a=Mesh.AllocateWritableMeshData(1);var x=a[0];x.SetVertexBufferParams(m.vertexCount,m.GetVertexAttributes());for(int i=0;i<m.vertexBufferCount;i++)x.GetVertexData<byte>(i).CopyFrom(d[0].GetVertexData<byte>(i));var b=d[0].GetIndexData<byte>();x.SetIndexBufferParams(b.Length/(m.indexFormat==IndexFormat.UInt16?2:4),m.indexFormat);x.GetIndexData<byte>().CopyFrom(b);x.subMeshCount=m.subMeshCount;for(int i=0;i<m.subMeshCount;i++)x.SetSubMesh(i,m.GetSubMesh(i));Mesh.ApplyAndDisposeWritableMeshData(a,copy);}
 copy.RecalculateBounds();return copy;}
 static Mesh Save(Mesh m,string key){
 string path=dir+key+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);m.name=key;
 if(old){EditorUtility.CopySerialized(m,old);EditorUtility.SetDirty(old);Object.DestroyImmediate(m);return old;}
 AssetDatabase.CreateAsset(m,path);return m;}
 static void Add(Transform p,Mesh mesh,Material mat,string id,bool stain=true){
 var go=new GameObject(id);go.layer=p.gameObject.layer;go.transform.SetParent(p,false);
 go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
 if(stain){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;}
 }
 // 움직이는 대문과 가로등은 부모별로, 담장은 가까운 구간별로 묶는다.
 public static string Garden(){
 var garden=GameObject.Find("Mansion_GroundsAndGarden").transform;
 if(garden.GetComponentsInChildren<MeshRenderer>().Any(r=>r.name.StartsWith("IronBatch")))return "already";
 int saved=0,id=0;
 var items=garden.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&r.sharedMaterials.Length==1&&r.sharedMaterial.name=="GM_Metal_WroughtIron"&&!r.name.StartsWith("HM_")&&r.lightmapIndex<0&&!r.HasPropertyBlock()).ToArray();
 foreach(var set in items.GroupBy(r=>(r.transform.parent,r.sharedMaterial,r.gameObject.layer,r.shadowCastingMode,cell:r.transform.parent==garden?Vector3Int.FloorToInt(r.bounds.center/14f):Vector3Int.zero))){
 if(set.Count()<3)continue;
 var p=set.Key.parent;var list=new List<CombineInstance>();
 foreach(var r in set)list.Add(new CombineInstance{mesh=Read(r.GetComponent<MeshFilter>().sharedMesh),transform=p.worldToLocalMatrix*r.localToWorldMatrix});
 var m=new Mesh{indexFormat=IndexFormat.UInt32};m.CombineMeshes(list.ToArray(),true,true,false);
 foreach(var a in list)Object.DestroyImmediate(a.mesh);
 string key="IronBatch"+id++;Add(p,Save(m,key),set.Key.sharedMaterial,key,false);
 var rr=p.Find(key).GetComponent<MeshRenderer>();rr.gameObject.layer=set.Key.layer;rr.shadowCastingMode=set.Key.shadowCastingMode;
 foreach(var r in set){r.enabled=false;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}
 saved+=set.Count()-1;}
 AssetDatabase.SaveAssets();EditorSceneManagerMark();return saved+" saved "+id+" clusters";}
 static void EditorSceneManagerMark()=>UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
 class Ink{
 public List<Vector3> v=new();List<Vector2> uv=new(),tile=new();List<Color> tint=new();List<int> ix=new();
 public void Tri(Vector3 a,Vector3 b,Vector3 c,Vector2 u,Vector2 w,Vector2 z,int j,float opacity=1){
 foreach(var p in new[]{a,b,c}){ix.Add(v.Count);v.Add(p);tile.Add(new Vector2(j%4,3-j/4));tint.Add(j>=9&&j<14?new Color(.096f,.071f,.054f,.86f):new Color(.46f+j%3*.105f,.025f,.014f,opacity));}
 uv.Add(u);uv.Add(w);uv.Add(z);}
 public void Quad(Vector3 p,Vector3 x,Vector3 y,int i){
 Tri(p-x-y,p-x+y,p+x+y,Vector2.zero,Vector2.up,Vector2.one,i);
 Tri(p-x-y,p+x+y,p+x-y,Vector2.zero,Vector2.one,Vector2.right,i);}
 public Mesh Bake(){var m=new Mesh();m.SetVertices(v);m.SetUVs(0,uv);m.SetUVs(1,tile);m.SetColors(tint);m.SetTriangles(ix,0);m.RecalculateBounds();return m;}
 }
 static bool Mark(Transform t,Ink ink,int j,Vector3 center,Vector3 normal,Vector3 across,float width,float height,float depth){
 var mf=t.GetComponentInChildren<MeshFilter>();var m=Read(mf.sharedMesh);
 var points=m.vertices.Select(p=>t.InverseTransformPoint(mf.transform.TransformPoint(p))).ToArray();
 var tri=m.triangles;Object.DestroyImmediate(m);
 var up=Vector3.Cross(across,normal);
 Vector2 Map(Vector3 v)=>new Vector2(.5f+Vector3.Dot(v-center,across)/width,.5f+Vector3.Dot(v-center,up)/height);
 int start=ink.v.Count;
 for(int k=0;k<tri.Length;k+=3){
 var a=points[tri[k]];var b=points[tri[k+1]];var c=points[tri[k+2]];
 var n=Vector3.Cross(b-a,c-a).normalized;if(Vector3.Dot(n,normal)<.31f)continue;
 if(Mathf.Abs(Vector3.Dot((a+b+c)/3-center,normal))>depth)continue;
 var u=Map(a);var w=Map(b);var z=Map(c);var min=Vector2.Min(u,Vector2.Min(w,z));var max=Vector2.Max(u,Vector2.Max(w,z));
 if(max.x<0||max.y<0||min.x>1||min.y>1)continue;
 var e=n*.002f;ink.Tri(a+e,b+e,c+e,u,w,z,j);}
 return ink.v.Count>start;}

// 바닥판의 폭은 일정하게 두고 파손된 판 수, 갈라진 단면, 들린 각도를 바꾼다.
static Mesh Rupture(int seed,float length,float width){
 var rnd=new System.Random(seed);float R()=>(float)rnd.NextDouble();
 var v=new List<Vector3>();var uv=new List<Vector2>();var tri=new[]{new List<int>(),new List<int>(),new List<int>(),new List<int>()};
 void Face(int m,Vector3 a,Vector3 b,Vector3 c,Vector3 d){
 int i=v.Count;v.AddRange(new[]{a,b,c,d});foreach(var p in new[]{a,b,c,d})uv.Add(new Vector2(p.x*.65f+p.y*.41f,p.z*1.35f+p.y*.9f));
 tri[m].AddRange(new[]{i,i+1,i+2,i,i+2,i+3});}
 int rows=Mathf.RoundToInt(width/.218f);float w=width/rows,tilt=(R()-.5f)*.56f;
 for(int i=0;i<rows;i++){
 float z=-width*.5f+i*w;float envelope=Mathf.Sqrt(1-Mathf.Pow((z+w*.5f)*2/width,2));
 float left=-length*(.29f+R()*.21f)*envelope,right=length*(.32f+R()*.18f)*envelope;
 float split=Mathf.Clamp(tilt*z+(R()-.5f)*length*.2f,left*.41f,right*.41f);
 Vector3 P(float x,float y,float b)=>new Vector3(x,y,z+b);
 Face(0,P(left,.002f,0),P(left,.002f,w),P(right,.002f,w),P(right,.002f,0));
 for(int j=0;j<2;j++){
 float edge=j==0?left:right,sign=j==0?-1:1;
 float gap=.09f+R()*.23f;
 float rise=(.028f+.41f*Mathf.Pow(R(),2))*envelope;int mat=R()<.48f?2:3;
 if(R()<.11f)continue;
 var prev=P(split+sign*gap,rise+.046f,.007f);
 for(int k=1;k<=5;k++){
 float b=.007f+(w-.014f)*k/5;
 var end=P(split+sign*(gap+(R()-.42f)*.27f),rise+.046f,b);
 var outer=P(edge,.034f,b);var outer0=P(edge,.034f,prev.z-z);
 Vector3 down=Vector3.down*.03f;
 void Quad(int m,Vector3 a,Vector3 c,Vector3 d,Vector3 e){if(j==0)Face(m,a,c,d,e);else Face(m,e,d,c,a);}
 Quad(mat,outer0,outer,end,prev);Quad(1,prev,end,end+down,prev+down);
 Quad(2,outer,outer0,outer0+down,outer+down);
 Quad(2,prev+down,end+down,outer+down,outer0+down);
 if(k==1)Quad(2,outer0,prev,prev+down,outer0+down);
 if(k==5)Quad(2,end,outer,outer+down,end+down);
 prev=end;}}}
 var m=new Mesh();m.SetVertices(v);m.SetUVs(0,uv);m.subMeshCount=4;for(int j=0;j<4;j++)m.SetTriangles(tri[j],j);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return m;}
 public static string Boards(){
 var g=GameObject.Find("GhostMansion").transform;var props=GameObject.Find("Mansion_Interior_Props_Root").transform;
 var old=g.Find("FracturedParquet");if(old)Object.DestroyImmediate(old.gameObject);
 var root=new GameObject("FracturedParquet").transform;root.SetParent(g,false);
 var mats=GameObject.Find("RE_Estate_LooseBuckled1").GetComponentInChildren<MeshRenderer>().sharedMaterials;
 var doors=g.GetComponentsInChildren<MeshRenderer>().Where(t=>t.name.Contains("stone_surround")).Select(t=>t.bounds.center).ToArray();
 var obstacles=props.GetComponentsInChildren<MeshRenderer>().Where(a=>a.enabled&&!a.transform.parent.name.Contains("Scuff")&&!a.transform.parent.name.Contains("LoosePost")&&!a.transform.parent.name.Contains("LooseLetters")).Select(t=>t.bounds).ToList();
 var log="";int id=0;
 void Try(float x,float y,float z,float length,float width,float angle){
 var rot=Quaternion.Euler(0,angle,0);var dx=rot*Vector3.right;var dz=rot*Vector3.forward;
 for(int trial=0;trial<180;trial++){
 var pos=new Vector3(x,y,z)+Quaternion.Euler(0,trial*137.5f,0)*Vector3.right*(trial*.032f);
 var wp=g.TransformPoint(pos);
 if(doors.Any(d=>Mathf.Abs(d.y-wp.y)<4&&Vector3.ProjectOnPlane(d-wp,Vector3.up).magnitude<length*.5f+3.1f))continue;
 var box=new Bounds(wp+Vector3.up*.21f,new Vector3(Mathf.Abs(dx.x)*length+Mathf.Abs(dz.x)*width,.46f,Mathf.Abs(dx.z)*length+Mathf.Abs(dz.z)*width));
 if(obstacles.Any(b=>b.Intersects(box)))continue;
 bool ok=true;
 for(int j=-2;j<=2&&ok;j++)for(int k=-1;k<=1;k++){
 var start=g.TransformPoint(pos+dx*j*length*.25f+dz*k*width*.5f)+Vector3.up*.85f;
 if(!Physics.Raycast(start,Vector3.down,out var hit,1f,~0,QueryTriggerInteraction.Ignore)||!hit.transform.name.ToLower().Contains("floor")||Mathf.Abs(hit.point.y-wp.y)>.09f)ok=false;}
 if(!ok)continue;
 var key="SplitBoard"+id;Add(root,Save(Rupture(731+id,length,width),key),mats[0],key,false);
 var obj=root.Find(key);obj.localPosition=pos;obj.localRotation=rot;obj.GetComponent<MeshRenderer>().sharedMaterials=mats;
 log+=id+" "+pos+" "+length+"x"+width+"\n";id++;obstacles.Add(box);return;}}
 Try(-34,.023f,-10,5.7f,2.7f,4);Try(-54,.023f,-9,4.6f,2.1f,-12);Try(-64,.023f,13,5.9f,2.9f,13);Try(-42,.023f,16,4.9f,1.9f,0);
 Try(-3,.023f,14,4.8f,2.65f,90);Try(-2,.023f,-9,5.2f,1.96f,90);
 Try(-55,.023f,-39,5.4f,2.2f,0);Try(-57,.023f,47,5.7f,2.25f,0);
 Try(-39,8.05f,-31,5.7f,2.35f,0);Try(-39,8.05f,37,5.25f,2.65f,0);
 Try(-1,8.05f,12,5.85f,2.1f,90);Try(-2,8.05f,-9,4.4f,1.8f,90);
 Try(-65,8.05f,-57,4.7f,1.86f,0);Try(-29,8.05f,-53,5.3f,2.7f,17);Try(-48,8.05f,54,4.65f,2.18f,90);
 EditorSceneManagerMark();AssetDatabase.SaveAssets();return log;}
public static string Paint(){
 var g=GameObject.Find("GhostMansion").transform;var props=GameObject.Find("Mansion_Interior_Props_Root").transform;
 var source=GameObject.Find("Manor_Stains_HandPlaced").transform;
 var mat=AssetDatabase.LoadAssetAtPath<Material>(dir+"Traces.mat");
 if(!mat){mat=new Material(Shader.Find("HGD/Mansion/SurfaceTrace"));mat.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(dir+"TraceAtlas.png");AssetDatabase.CreateAsset(mat,dir+"Traces.mat");}
 if(!mat.mainTexture||ShaderUtil.ShaderHasError(mat.shader))return "material error";
 foreach(var t in new[]{g,props}.SelectMany(p=>p.GetComponentsInChildren<MeshFilter>(true)).Where(f=>f.name.StartsWith("PatinaBatch")).ToArray())Object.DestroyImmediate(t.gameObject);
 var old=GameObject.Find("Mansion___Haunted_Scorch___Blood_Decals").GetComponent<MeshFilter>();
 if(old.sharedMesh.name!="RevisedEntrance"){
 var cut=Read(old.sharedMesh);cut.SetTriangles(cut.GetTriangles(8).Skip(6).ToArray(),8);
 old.sharedMesh=Save(cut,"RevisedEntrance");PrefabUtility.RecordPrefabInstancePropertyModifications(old);}
 var cells=new SortedDictionary<string,Ink>();int id=0,count=0;
 void Place(Vector3 p,Vector3 x,Vector3 y,int j){
 var v=g.InverseTransformPoint(p);var cell=Mathf.FloorToInt(v.x/16)+"_"+Mathf.FloorToInt(v.z/16)+"_"+(v.y>8?2:1);
 if(!cells.TryGetValue(cell,out var ink))cells[cell]=ink=new Ink();
 ink.Quad(v,g.InverseTransformVector(x),g.InverseTransformVector(y),j);count++;}
 foreach(Transform t in source){
 int j=int.Parse(t.name.Split('_')[1]);
 Place(t.position,t.TransformVector(Vector3.right*.5f),t.TransformVector(Vector3.up*.5f),j);
 t.GetComponent<MeshRenderer>().enabled=false;}
 void Floor(float x,float y,float z,float angle,float w,float h,int j){
 var q=Quaternion.AngleAxis(angle,Vector3.up);Place(g.TransformPoint(x,y,z),g.TransformVector(q*Vector3.right*w*.5f),g.TransformVector(q*Vector3.forward*h*.5f),j);}
 Floor(-.17f,.018f,3.08f,154,3.85f,2.45f,14);Floor(-1.93f,.019f,3.56f,23,2.4f,1.27f,15);
 Floor(-2.44f,.019f,3.87f,195,1.86f,.55f,4);Floor(.91f,.019f,2.64f,30,1.45f,1.3f,6);
 var rand=new System.Random(371);float F()=> (float)rand.NextDouble();
 // 흘러내린 얼룩과 바닥에 이어지는 자국을 한 군데씩 묶는다.
 int streaks=0,spills=0;var spots=new List<Vector3>();var random=new System.Random(905);
 float R()=> (float)random.NextDouble();
 foreach(Transform zone in props)foreach(Transform item in zone){
 var pt=g.InverseTransformPoint(item.position);var key=item.name;
 if(Mathf.Min(Mathf.Abs(pt.y-.023f),Mathf.Abs(pt.y-8.05f))>.045f)continue;
 bool seat=key.Contains("Seat")||key.Contains("Chair")||key.Contains("CastDown")||key.Contains("Pew");
 bool accident=key.Contains("Buckled")||key.Contains("Ruin")||key.Contains("Fallen")||key.Contains("Collapsed")||key.Contains("Chandelier");
 if((seat||accident||key.Contains("Scuffs")||key.Contains("Travel"))&&R()<(accident?.83f:.48f)){
 var at=item.position+item.forward*(.71f+.43f*R())+item.right*(R()-.5f);
 var rot=Quaternion.Euler(0,R()*360,0);var size=1.8f+R()*2.2f;
 if(!spots.Any(v=>(v-at).sqrMagnitude<3f)){
 spots.Add(at);Place(at+Vector3.up*.008f,rot*Vector3.right*size*.52f,rot*Vector3.forward*size*.39f,R()<.48f?14:random.Next(3));
 Place(at+rot*Vector3.right*.8f+Vector3.up*.009f,rot*Vector3.right*1.33f,rot*Vector3.forward*.88f,15);
 if(R()<.7f)Place(at-rot*Vector3.right*.93f+Vector3.up*.009f,rot*Vector3.right*1.22f,rot*Vector3.forward*.45f,random.Next(3,6));spills++;}}
 if(R()>.52f)continue;
 var start=item.position+Vector3.up*(1.4f+R()*1.32f);
 foreach(var d in new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back}){
 if(!Physics.Raycast(start,d,out var hit,5.1f,~0,QueryTriggerInteraction.Ignore)||!hit.transform.IsChildOf(g)||!hit.transform.name.ToLower().Contains("wall")||Vector3.Dot(hit.normal,-d)<.999f)continue;
 if(spots.Any(v=>(v-hit.point).sqrMagnitude<10.5f))continue;
 var side=Vector3.Cross(Vector3.up,d);float hw=1.04f+R()*.66f,hh=Mathf.Min(start.y-item.position.y-.15f,1.3f+R()*.7f);
 bool good=true;
 for(int u=-1;u<=1;u++)for(int v=-1;v<=1;v++)if(!Physics.Raycast(hit.point-d*.34f+side*u*hw+Vector3.up*hh*v,d,out var bh,.39f)||Mathf.Abs(bh.distance-.34f)>.006f)good=false;
 if(!good)continue;spots.Add(hit.point);
 var mid=hit.point-d*.015f;Place(mid,side*hw,Vector3.up*hh,random.Next(6,9));
 Place(mid+side*(R()-.5f)*hw+Vector3.up*.19f,side*hw*.81f,Vector3.up*hh*.49f,R()<.4f?14:random.Next(3,6));
 if(R()<.73f)Place(mid+side*.18f,side*hw*.93f,Vector3.up*hh,15);
 streaks++;break;}}
 var log="";int chairs=0,beds=0,mirrors=0,shelves=0,sofas=0,walls=0;
 foreach(Transform room in props)foreach(Transform t in room){
 var name=t.name;var r=t.GetComponentInChildren<MeshRenderer>();if(!r)continue;
 var p=g.InverseTransformPoint(t.position);
 if((Mathf.Abs(p.y-.023f)<.04f||Mathf.Abs(p.y-8.05f)<.04f)&&
 (name.Contains("Chair")||name.Contains("Seat")||name.Contains("Collapsed")||name.Contains("Pew")||name.Contains("Fallen")||name.Contains("Trunk")||name.Contains("Portmanteau")||name.Contains("Snapped")||name.Contains("Table")||name.Contains("Crates"))&&F()<.46f){
 var v=g.InverseTransformPoint(t.position+t.forward*(.48f+F()*.63f));Floor(v.x,p.y+.008f,v.z,F()*360,.75f+F()*2,.55f+F(),new[]{3,4,5,6,7,8,14,15}[rand.Next(8)]);}
 bool book=name.Contains("Bookcase")||name.Contains("Scriptorium")||name.Contains("LibWall");
 if((book||name.Contains("Wardrobe")||name.Contains("Vanity")||name.Contains("Cabinet"))&&F()<.67f){
 Vector3 d=-t.forward;var start=t.position+Vector3.up*(1.27f+F()*.9f)+t.right*(r.bounds.extents.magnitude*.61f);
 if(Physics.Raycast(start,d,out var hit,2.1f,~0,QueryTriggerInteraction.Ignore)&&hit.transform.IsChildOf(g)&&hit.transform.name.ToLower().Contains("wall")&&Vector3.Dot(hit.normal,-d)>.999f){
 bool ok=true;foreach(float x in new[]{-.75f,.75f})foreach(float y in new[]{-.96f,.96f})if(!Physics.Raycast(hit.point-d*.3f+t.right*x+Vector3.up*y,d,out var h,.34f)||Mathf.Abs(h.distance-.3f)>.007f)ok=false;
 if(ok){Place(hit.point-d*.011f,t.right*.74f,Vector3.up*.93f,rand.Next(6,9));walls++;}}}
 var ink=new Ink();bool yes=false;
 bool Top(float x,float y,float z,float w,float h,int j,float dep)=>Mark(t,ink,j,new Vector3(x,y,z),Vector3.up,Vector3.right,w,h,dep);
 bool Face(float x,float y,float z,float w,float h,int j,float dep)=>Mark(t,ink,j,new Vector3(x,y,z),Vector3.forward,Vector3.left,w,h,dep);
 if(name.Contains("LooseQuilt")&&p.y>1&&p.y%8>.85f&&beds++%3!=1)yes=Top(.08f,.13f,.08f,1.39f,1.14f,14,.5f);
 else if(name=="Bed_IronSingle"||name=="RE_Bed_ServantOakB")yes=Top(.12f,1,.61f,1.28f,1.67f,1,.51f);
 else if((name.Contains("Seat")||name.Contains("Chair")||name.Contains("Armchair"))&&(chairs++%5==1||chairs%5==1||chairs%5==4)){yes=Top((chairs%3-1)*.11f,.68f,.06f,1.26f,1.14f,chairs%2==0?14:chairs%3,.46f);yes|=Face(.03f,1.18f,-.36f,1.22f,1.48f,6+chairs%3,.48f);}
 else if(name.Contains("Sofa_")||name=="VelvetSettee"&&sofas++==1){yes=Top(.46f,.79f,.28f,1.72f,1.01f,14,.48f);yes|=Face(.82f,1.17f,-.45f,1.31f,1.13f,6,.39f);}
 else if(book&&shelves++%3==0)yes=Face(-.31f,1.86f,.38f,1.5f,2.56f,7,.45f);
 else if((name.Contains("ChevalMirror")||name.Contains("PierMirror"))&&mirrors++%3==0)yes=Face(.28f,1.86f,.08f,.94f,1.36f,8,.34f);
 if(!yes)continue;
 string key="PatinaBatchProp"+id++;Add(t,Save(ink.Bake(),key),mat,key);var lod=t.GetComponent<LODGroup>();if(lod){var levels=lod.GetLODs();levels[0].renderers=t.GetComponentsInChildren<Renderer>(true);lod.SetLODs(levels);}log+=name+" ";}
 foreach(var kv in cells){var key="PatinaBatch"+kv.Key;Add(g,Save(kv.Value.Bake(),key),mat,key);}
 EditorSceneManagerMark();AssetDatabase.SaveAssets();return streaks+" extra walls "+spills+" spills "+count+" marks "+walls+" walls "+cells.Count+" batches "+id+" "+log;}
}
