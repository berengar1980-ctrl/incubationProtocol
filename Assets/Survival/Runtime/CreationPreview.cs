using UnityEngine;
namespace SurvivalWorld
{
    public sealed class CreationPreview : MonoBehaviour
    {
        public GameObject modelPrefab;
        public AnimationCatalog catalog;
        BakedMotion motion;
        public int ClipCount=>motion?motion.ClipCount:0;
        public string ClipName(int i)=>motion?motion.ClipName(i):"Stand";
        Camera previewCamera;
        GameObject stage,model;
        RenderTexture surface;
        CharacterAppearance appearance;
        public Texture Texture=>surface;
        public void Open(int style)
        {
            if(stage||!modelPrefab)return;
            stage=new GameObject("Character creation preview");stage.transform.position=new Vector3(0,1000,0);
            model=Instantiate(modelPrefab,stage.transform);model.transform.localPosition=Vector3.zero;model.transform.localRotation=Quaternion.Euler(0,165,0);
            foreach(var t in model.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
            appearance=model.GetComponentInChildren<CharacterAppearance>(true);motion=model.GetComponentInChildren<BakedMotion>(true);
            if(appearance)appearance.Apply(style);
            var cameraObject=new GameObject("Preview camera");cameraObject.transform.SetParent(stage.transform,false);
            cameraObject.transform.localPosition=new Vector3(0,1.15f,-3.3f);
            cameraObject.transform.LookAt(stage.transform.position+Vector3.up*.92f);
            previewCamera=cameraObject.AddComponent<Camera>();previewCamera.clearFlags=CameraClearFlags.SolidColor;
            previewCamera.backgroundColor=new Color(.095f,.12f,.14f);previewCamera.cullingMask=1<<31;previewCamera.fieldOfView=36;
            previewCamera.nearClipPlane=.1f;previewCamera.farClipPlane=12;previewCamera.depth=-10;
            surface=new RenderTexture(512,640,24);surface.Create();previewCamera.targetTexture=surface;
            var lamp=new GameObject("Preview light");lamp.transform.SetParent(stage.transform,false);lamp.transform.localPosition=new Vector3(-1,2,-2);
            var light=lamp.AddComponent<Light>();light.type=LightType.Point;light.range=8;light.intensity=3;light.cullingMask=1<<31;
        }
        public void Play(int index)
        {
            if(motion)motion.Preview(index);
        }
        public void SetStyle(int style){if(appearance)appearance.Apply(style);}
        public void Rotate(float angle){if(model)model.transform.localRotation=Quaternion.Euler(0,angle,0);}
        public void Close()
        {
            if(previewCamera)previewCamera.targetTexture=null;
            if(stage)Destroy(stage);if(surface){surface.Release();Destroy(surface);}
            stage=null;surface=null;model=null;appearance=null;previewCamera=null;
        }
        void OnDestroy()=>Close();
    }
}
