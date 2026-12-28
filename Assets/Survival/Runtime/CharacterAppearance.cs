using UnityEngine;
namespace SurvivalWorld
{
    // One small network value for repeatable appearance across clients.
    public sealed class CharacterAppearance : MonoBehaviour
    {
        public GameObject hoodDown,hoodUp,cap;
        public Renderer[] hoodRenderers, trousers,capRenderers;
        public static readonly string[] Colors={"Original","Oliv","Grau","Schwarz","Blau","Sand","Rot"};
        public Texture2D neutralTexture;
        public static Color Tint(int i)=>i switch{
            1=>new Color(.65f,.78f,.48f),2=>new Color(.68f,.70f,.75f),3=>new Color(.28f,.29f,.30f),
            4=>new Color(.48f,.65f,.95f),5=>new Color(1,.86f,.62f),6=>new Color(.92f,.12f,.14f),_=>Color.white};
        public static int Pack(int hoodie,int pants,bool hood,bool hat)=>Mathf.Clamp(hoodie,0,6)+7*Mathf.Clamp(pants,0,6)+(hood?49:0)+(hat?98:0);
        public static int Clamp(int value)=>Mathf.Clamp(value,0,195);
        public static void Unpack(int value,out int hoodie,out int pants,out bool hood,out bool hat)
        {value=Clamp(value);hoodie=value%7;pants=value/7%7;hood=(value/49%2)==1;hat=value/98==1;}
        void SetColor(Renderer[] renderers,int index)
        {
            if(renderers==null)return;
            Color tint=Tint(index);
            var block=new MaterialPropertyBlock();
            foreach(var r in renderers)
            {
                if(!r)continue;r.GetPropertyBlock(block);if(r.sharedMaterial&&r.sharedMaterial.HasProperty("_BaseMap"))block.SetTexture("_BaseMap",index==0||!neutralTexture?r.sharedMaterial.GetTexture("_BaseMap"):neutralTexture);block.SetColor("_BaseColor",tint);block.SetColor("_Color",tint);r.SetPropertyBlock(block);
            }
        }
        int lastStyle=-1;
        public void Apply(int data)
        {
            data=Clamp(data);if(data==lastStyle)return;lastStyle=data;
            Unpack(data,out int hoodie,out int pants,out bool hood,out bool hat);
            if(hoodDown)hoodDown.SetActive(!hood||!hoodUp);
            if(hoodUp)hoodUp.SetActive(hood);
            // The supplied hood encloses the cap; prevent visible clipping.
            if(cap)cap.SetActive(hat&&!hood);
            SetColor(hoodRenderers,hoodie);SetColor(trousers,pants);SetColor(capRenderers,hoodie);
        }
    }
}
