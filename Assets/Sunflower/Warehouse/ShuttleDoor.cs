using UnityEngine;

namespace Sunflower
{
    [SelectionBase, DisallowMultipleComponent]
    public sealed class ShuttleDoor : MonoBehaviour
    {
        [SerializeField, HideInInspector] Transform rearLeaf, frontLeaf;
        [SerializeField, HideInInspector] bool startOpen=true;
        [SerializeField, HideInInspector] Collider[] coachColliders;
        [SerializeField, Min(.25f)] float seconds=1.1f;
        float fraction;
        bool targetOpen;
        readonly Collider[] overlaps=new Collider[24];
        public Transform RearLeaf => rearLeaf;
        public Transform FrontLeaf => frontLeaf;
        public bool IsOpen => Application.isPlaying ? fraction>=1f : startOpen;
        public bool IsClosed => Application.isPlaying ? fraction<=0f : !startOpen;
        public bool Opening => targetOpen;

        void Awake()
        {
            targetOpen=startOpen;
            fraction=startOpen?1f:0f;
            Pose(fraction);
        }
        public void Open()=>targetOpen=true;
        public void Close()=>targetOpen=false;
        public void Toggle()=>targetOpen=!targetOpen;

        void Update()=>Advance(Time.deltaTime);
        void Advance(float dt)
        {
            if(!rearLeaf || !frontLeaf || (targetOpen?IsOpen:IsClosed))return;
            // Do not close on passengers. Reversing never sweeps into the steps.
            if(!targetOpen && Blocked(3.72f,.79f))targetOpen=true;
            if(targetOpen && Blocked(2.62f,.40f))return;
            fraction=Mathf.MoveTowards(fraction,targetOpen?1f:0f,dt/Mathf.Max(seconds,.25f));
            Pose(fraction);
        }
        bool Blocked(float z,float halfDepth)
        {
            var center=transform.TransformPoint(1.39f,1.31f,z);
            var half=Vector3.Scale(transform.lossyScale,new Vector3(.32f,1.26f,halfDepth));
            int n=Physics.OverlapBoxNonAlloc(center,half,overlaps,transform.rotation,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(System.Array.IndexOf(coachColliders,overlaps[i])<0)return true;
            return n==overlaps.Length;
        }
        void Pose(float t)
        {
            if(!rearLeaf || !frontLeaf)return;
            // Clear the jamb before translating, then nest the two panels on separate rails.
            float plug=Mathf.SmoothStep(0,1,t/.23f);
            float slide=Mathf.SmoothStep(0,1,(t-.23f)/.77f);
            rearLeaf.localPosition=new Vector3(1.365f+.07f*plug,0,Mathf.Lerp(3.38f,2.626f,slide));
            frontLeaf.localPosition=new Vector3(1.365f+.185f*plug,0,Mathf.Lerp(4.08f,2.626f,slide));
        }
#if UNITY_EDITOR
        public void SetPreview(bool open,Transform rear,Transform front)
        {
            if(Application.isPlaying)return;
            rearLeaf=rear;frontLeaf=front;
            if(coachColliders==null || coachColliders.Length==0)
                coachColliders=GetComponentsInChildren<Collider>(true);
            startOpen=open;
            Pose(open?1f:0f);
        }
#endif
    }
}
