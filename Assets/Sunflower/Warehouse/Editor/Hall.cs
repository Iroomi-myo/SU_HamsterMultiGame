using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using static UnityEngine.Mathf;

namespace Sunflower.Editor
{
    public static partial class WarehouseStudio
    {
        // Local +Z faces outdoors for all four facades.
        static void Lower(Transform p,float from,float to)
        {
            int count=Max(1,RoundToInt((to-from)/4));
            float step=(to-from)/count;
            for(int i=0;i<count;i++){
                var obj=KitPart(p,"Modular/SM_Wall_4m",V(from+(i+.5f)*step,0,.125f),V(step/4,1,1));
                Refinish(obj,"Enamel");
            }
            var col=p.gameObject.AddComponent<BoxCollider>();
            col.center=V((from+to)/2,2,.125f);col.size=V(to-from,4,.25f);
        }

        static void Floor()
        {
            const int nx=10,nz=8;
            for(int j=0;j<nz;j++){
                var row=Group("Slabs "+(j+1),floor,0,0,((j+.5f)/nz-.5f)*D);
                for(int i=0;i<nx;i++){
                    var tile=KitPart(row,"Modular/SM_Floor_4m",V(((i+.5f)/nx-.5f)*W,0,0),V(W/nx/4,1,D/nz/4));
                    Refinish(tile,"Concrete",true);
                    tile.transform.localRotation=Quaternion.Euler(0,(i+3*j)%3==0?180:0,0);
                }
            }
            var plane=floor.gameObject.AddComponent<BoxCollider>();
            plane.size=V(W,.2f,D);plane.center=V(0,-.1f,0);
            var edge=Group("Paint • perimeter",floor);
            foreach(int s in new[]{-1,1}){
                Box(edge,"Edge","Line",V(s*(W/2-2),.002f,0),V(.16f,.004f,D-4));
                Box(edge,"Edge","Line",V(0,.002f,s*(D/2-2)),V(W-4.16f,.004f,.16f));
                for(int i=0;i<6;i++)
                    Box(edge,"Dock guide","Line",V(-4+s*4.45f,.002f,D/2-2.65f-i*1.12f),V(.21f,.004f,.79f));
                Box(edge,"Corner","Line",V(-4+s*3.78f,.002f,D/2-8.51f),V(1.25f,.004f,.19f));
            }
        }

        static void Portal(Transform p,int index)
        {
            var t=Group("Pier "+index,p,0,0,-.49f);
            Box(t,"Cast shoe","Graphite",V(0,.105f,0),V(1.03f,.21f,.94f),false,"Foot");
            Box(t,"Crash guard","Gold",V(0,.76f,0),V(.89f,1.1f,.84f),false,"Foot");
            Box(t,"Warning","Safety",V(0,.76f,-.436f),V(.69f,.88f,.027f));
            Box(t,"Cap","Graphite",V(0,1.37f,0),V(.93f,.12f,.88f));
            float length=H-1.43f;
            Box(t,"Rolled upright","Steel",V(0,1.43f+length/2,0),V(.56f,length,.59f),false,"Column");
            foreach(int side in new[]{-1,1}){
                var lip=Box(t,"I flange","Flange",V(0,1.43f+length/2,side*.31f),V(.73f,length,.082f),false,"Column");
                for(int j=0;j<2;j++)
                    Box(t,"Rivet","Ivory",V(.24f*side,1.7f+j*.32f,-.373f),V(.065f,.065f,.045f));
            }
            Box(t,"Gusset","Steel",V(0,H-1.67f,-.35f),V(.8f,.53f,.1f));
            Beam(t,V(0,H-3.25f,-.32f),V(0,H-1.48f,-2.46f),.21f,.26f);
            var c=t.gameObject.AddComponent<BoxCollider>();c.size=V(1,1.43f,.94f);c.center=V(0,.715f,0);
            c=t.gameObject.AddComponent<BoxCollider>();c.size=V(.78f,length,.74f);c.center=V(.02f,1.43f+length/2,0);
        }

        static void Sides(int s)
        {
            float pitch=D/Bays;
            var p=Group(s<0?"West • sun":"East",walls,s*W/2,0,0,s*90);
            var win=Group("Clerestory",windows,s*W/2,0,0,s*90);
            var frame=Group("Side columns",steel,s*W/2,0,0,s*90);
            for(int i=0;i<Bays;i++){
                float x=(i+.5f)*pitch-D/2;
                var bay=Group("Wall "+(i+1),p,x);
                Lower(bay,-pitch/2,pitch/2);
                Box(bay,"Parapet","Panel",V(0,4.91f,.125f),V(pitch,1.82f,.25f),true);
                Box(bay,"Fascia","Panel",V(0,(H+8.52f)/2,.125f),V(pitch,H-8.52f,.25f),true);
                Box(bay,"Lintel","Flange",V(0,4.02f,-.065f),V(pitch,.135f,.13f));
                float span=pitch-1;
                var t=Group("Light "+(i+1),win,x,7.17f);
                foreach(int end in new[]{-1,1}){
                    Box(t,"Reveal","Ivory",V(end*(pitch/2-.25f),0,.125f),V(.5f,2.7f,.25f),true);
                    Box(t,"Channel","Steel",V(0,end*1.295f,.035f),V(span,.11f,.32f));
                    Box(t,"Jamb","Steel",V(end*(span/2-.06f),0,.055f),V(.12f,2.48f,.29f));
                }
                // Luminous backing does not cast shadows. The structural bars do.
                Box(t,"Translucent daylight","Glass",V(0,0,.21f),V(span,2.7f,.025f),true);
                Box(t,"Transom","Graphite",V(0,.21f,.03f),V(span,.091f,.18f));
                for(int j=-2;j<=2;j++)Box(t,"Mullion","Steel",V(j*span/6,0,.03f),V(j==0?.132f:.074f,2.48f,.16f));
                Box(t,"Lip","Ivory",V(0,-1.39f,-.105f),V(span+.27f,.085f,.23f));
            }
            for(int i=0;i<=Bays;i++)Portal(Group("Grid "+i,frame,Lerp(-D/2+.55f,D/2-.55f,i/(float)Bays)),i);
        }

        static void End(int s)
        {
            var p=Group(s>0?"Dispatch":"South • artwork reserve",walls,0,0,s*D/2,s>0?0:180);
            if(s<0){
                Lower(p,-W/2,W/2);
                Box(p,"Interior liner","Panel",V(0,(H+4)/2,.02f),V(W,H-4,.04f),true);
                Box(p,"Exterior seam cover","Steel",V(0,4,.315f),V(W,.18f,.16f));
                for(int i=0;i<10;i++){
                    var panel=KitPart(p,"Modular/SM_Wall_Ext_4m",V((i-4.5f)*W/10,4,.165f),V(W/40,(H-4)/4,1));
                    foreach(var col in panel.GetComponents<Collider>())col.enabled=false;
                }
            }else{
                Lower(p,-W/2,-8); Lower(p,0,8); Lower(p,9.24f,W/2);
                Box(p,"Overlight","Enamel",V(8.62f,3.15f,.125f),V(1.24f,1.7f,.25f),true);
                Box(p,"West spandrel","Panel",V((-W/2-8)/2,5,.125f),V(W/2-8,2,.25f),true);
                Box(p,"East spandrel","Panel",V(W/4,5,.125f),V(W/2,2,.25f),true);
                Box(p,"Head plate","Steel",V(-4,5.8f,.125f),V(8,.4f,.25f),true);
                for(int k=0;k<8;k++)Box(p,"Gable","Panel",V((k-3.5f)*W/8,(6+H)/2,.125f),V(W/8,H-6,.25f),true);
            }
            foreach(int i in new[]{-16,-10,2,12,16}){
                var pier=Group("End stiffener",p,i,0,-.17f);
                Box(pier,"Steel","Steel",V(0,H/2,0),V(.386f,H,.32f),true,"Column");
                Box(pier,"Heel","Graphite",V(0,.067f,-.036f),V(.67f,.134f,.55f));
                Box(pier,"Collar","Graphite",V(0,1.185f,-.025f),V(.606f,.085f,.47f));
                Box(pier,"Kick plate","Gold",V(0,.64f,-.02f),V(.55f,1.012f,.44f),true,"Foot");
            }
            foreach(float x in new[]{-13,5,14}){
                var vent=Group("Louvre",p,x,7.2f,-.06f);
                Box(vent,"Cavity","Graphite",Vector3.zero,V(2.82f,1.34f,.16f));
                for(int j=0;j<6;j++) Box(vent,"Blade","Flange",V(0,.50f-j*.2f,-.144f),V(2.64f,.085f,.19f)).localRotation=Quaternion.Euler(-19,0,0);
            }
            Box(p,"Girt","Steel",V(0,6.12f,-.085f),V(W,.18f,.17f));
            foreach(int x in new[]{-1,1}) Box(p,"Corner","Graphite",V(x*(W/2+.125f),H/2,.125f),V(.25f,H,.25f),true);
        }

        static void Entrances()
        {
            var t=Group("Freight • 8 m",doors,-4,0,D/2);
            Box(t,"Closed rolling door","Inset",V(0,2.8f,.135f),V(8,5.6f,.21f),true);
            for(int j=0;j<26;j++)Box(t,"Slat","Roll",V(0,.19f+j*.206f,-.023f),V(7.98f,.196f,.106f));
            for(int k=-1;k<=1;k++){
                Box(t,"Inset grip","Graphite",V(2.68f*k,.92f,-.092f),V(.53f,.139f,.05f));
                Box(t,"Grip","Flange",V(2.68f*k,.962f,-.136f),V(.42f,.043f,.06f));
            }
            Box(t,"Rubber seal","Graphite",V(0,.067f,-.042f),V(8,.134f,.19f));
            foreach(int s in new[]{-1,1}){
                Box(t,"Guide","Graphite",V(4.16f*s,2.8f,-.17f),V(.36f,5.6f,.34f),true);
                Box(t,"Safety sleeve","Safety",V(4.16f*s,1.08f,-.352f),V(.325f,2.11f,.035f));
                KitPart(t,"Props/SM_Bollard",V(s*4.58f,0,-.94f),Vector3.one);
                Box(t,"Beacon base","Graphite",V(s*4.85f,4.68f,-.146f),V(.31f,.43f,.3f));
                Box(t,"Beacon","Amber",V(s*4.85f,4.7f,-.328f),V(.2f,.29f,.15f));
            }
            Box(t,"Roll housing","Gold",V(0,5.71f,-.38f),V(8.96f,.73f,.77f),false,"Hood");
            Box(t,"Undercut","Graphite",V(0,5.34f,-.524f),V(8.54f,.105f,.31f));
            Box(t,"Motor","Steel",V(4.72f,5.71f,-.38f),V(.47f,.7f,.71f),false,"Foot");
            var door=Group("Personnel",doors,8.62f,0,D/2);
            KitPart(door,"Modular/SM_Door_Single",V(.58f,.01f,.062f),Vector3.one);
            foreach(int s in new[]{-1,1})Box(door,"Frame","Graphite",V(.659f*s,1.15f,0),V(.17f,2.3f,.35f),true);
            Box(door,"Threshold","Graphite",V(0,.012f,.05f),V(1.2f,.024f,.36f));
            Box(door,"Head","Oxide",V(0,2.35f,-.09f),V(1.53f,.16f,.39f));
            Box(door,"Hood","Steel",V(0,2.71f,-.34f),V(1.84f,.15f,.72f),false,"Hood");
            Box(door,"Task light","Tube",V(0,2.615f,-.52f),V(1.13f,.061f,.12f));
            var box=Group("Disconnect",doors,1.26f,0,D/2-.16f);
            Box(box,"Enclosure","Gold",V(0,1.35f,0),V(.44f,.65f,.32f),true,"Foot");
            Box(box,"Face","Graphite",V(0,1.37f,-.176f),V(.32f,.47f,.04f));
            Box(box,"Relay","Oxide",V(-.073f,1.29f,-.217f),V(.094f,.094f,.054f));
            Box(box,"Reset","Ivory",V(.073f,1.29f,-.217f),V(.094f,.094f,.054f));
            Box(box,"Lamp","Amber",V(0,1.48f,-.215f),V(.16f,.09f,.04f));
            Box(box,"Conduit","Steel",V(0,3.8f,.08f),V(.067f,4.3f,.067f));
        }

        static void Trusses()
        {
            Box(roof,"Deck","Roof",V(0,H+.11f,0),V(W+.7f,.22f,D+.7f),true);
            for(int j=-9;j<=9;j++)
                Box(roof,"Purlin","Flange",V(j*W/20,H-.104f,0),V(.15f,.208f,D));
            for(int i=0;i<=Bays;i++){
                var t=Group("Warren "+(i+1),steel,0,H-1.47f,Lerp(-D/2+.55f,D/2-.55f,i/(float)Bays));
                for(int j=0;j<2;j++){
                    Box(t,"Chord","Steel",V(0,j*1.16f,0),V(W-1.16f,.21f,.31f));
                    Box(t,"Plate","Flange",V(0,j*1.16f-.107f,0),V(W-1.16f,.045f,.42f));
                }
                for(int j=0;j<20;j++){
                    float x=(W-1.32f)/20;
                    Beam(t,V((j-10)*x,(j%2)*1.16f,0),V((j-9)*x,(1-j%2)*1.16f,0),.128f,.15f);
                    if(j%2==1)Box(t,"Knot","Steel",V((j-9)*x,0,0),V(.43f,.33f,.344f));
                }
            }
            foreach(int s in new[]{-1,1}){
                var run=Group("Service main",roof,s*(W/2-3.18f),H-2.11f,0);
                Box(run,"Red oxide","Oxide",Vector3.zero,V(.146f,.146f,D));
                for(int i=0;i<=Bays;i++){
                    float z=Lerp(-D/2+.55f,D/2-.55f,i/(float)Bays);
                    Box(run,"Clip","Graphite",V(0,.31f,z),V(.08f,.62f,.09f));
                    Box(run,"Flange","Oxide",V(0,0,z),V(.22f,.22f,.16f));
                }
            }
            for(int i=0;i<Bays;i++)for(int j=-1;j<=1;j++){
                float z=(i+.5f)*D/Bays-D/2;
                var lamp=Group("Twin fluorescent",lights,j*W*.26f,H-2.48f,z);
                foreach(int end in new[]{-1,1}){
                    Box(lamp,"Drop","Graphite",V(end*1.11f,1.24f,0),V(.032f,2.48f,.032f));
                    Box(lamp,"Tube","Tube",V(0,-.13f,end*.125f),V(2.74f,.105f,.114f));
                }
                Box(lamp,"Shade","Flange",Vector3.zero,V(3.04f,.17f,.58f),false,"LampShell");
                Box(lamp,"Reflector","Ivory",V(0,-.087f,0),V(2.89f,.032f,.48f));
            }
            foreach(int s in new[]{-1,1})foreach(int k in new[]{-1,1}){
                var obj=KitPart(lights,"Props/SM_Lamp_Industrial",V(s*15,H-1.61f,k*(D/2-.55f)),Vector3.one);
                foreach(var l in obj.GetComponentsInChildren<Light>())l.enabled=false;
            }
        }
    }
}
