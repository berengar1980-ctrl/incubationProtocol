using UnityEngine;
namespace SurvivalWorld
{
    public sealed class SurvivalHud : MonoBehaviour
    {
        public GameSession session;
        GUIStyle panel, heading, body, barText;
        Texture2D pixel;
        public CreationPreview creation;
        int hoodColor,pantsColor;
        bool hood,hat,confirmed,loaded;
        float rotation=165;
        int previewClip=-1;
        void Creation()
        {
            if(!loaded)
            {
                loaded=true;session.LocalStyle=PlayerPrefs.GetInt("IP.appearance",0);
                CharacterAppearance.Unpack(session.LocalStyle,out hoodColor,out pantsColor,out hood,out hat);
            }
            if(creation)creation.Open(session.LocalStyle);
            float w=Mathf.Min(900,Screen.width-24),h=Mathf.Min(525,Screen.height-24);
            GUILayout.BeginArea(new Rect((Screen.width-w)/2,(Screen.height-h)/2,w,h),panel);
            GUILayout.Label("incubationProtocol  /  Charakter erstellen",heading);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(w*.49f));
            var previewRect=GUILayoutUtility.GetRect(w*.45f,Mathf.Max(120,h-130));
            if(creation&&creation.Texture)GUI.DrawTexture(previewRect,creation.Texture,ScaleMode.ScaleToFit);
            rotation=GUILayout.HorizontalSlider(rotation,0,360);
            if(creation)creation.Rotate(rotation);
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("Hoodie-Farbe",body);
            hoodColor=Swatches(hoodColor);
            GUILayout.Space(10);GUILayout.Label("Hosenfarbe",body);
            pantsColor=Swatches(pantsColor);
            GUILayout.Space(10);
            hood=GUILayout.Toggle(hood,"Kapuze hoch");
            hat=GUILayout.Toggle(hat,"Basecap (bei Kapuze ausgeblendet)");
            session.LocalStyle=CharacterAppearance.Pack(hoodColor,pantsColor,hood,hat);
            if(creation)creation.SetStyle(session.LocalStyle);
            if(creation&&creation.ClipCount>0)
            {
                GUILayout.Space(8);GUILayout.Label(previewClip<0?"Animationsvorschau: Stand":creation.ClipName(previewClip),body);
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("‹")){previewClip=previewClip<=0?creation.ClipCount-1:previewClip-1;creation.Play(previewClip);}
                if(GUILayout.Button("Stand")){previewClip=-1;creation.Play(-1);}
                if(GUILayout.Button("›")){previewClip=(previewClip+1)%creation.ClipCount;creation.Play(previewClip);}
                GUILayout.EndHorizontal();
            }
            GUILayout.FlexibleSpace();
            if(GUILayout.Button("Charakter übernehmen",GUILayout.Height(38)))
            {
                PlayerPrefs.SetInt("IP.appearance",session.LocalStyle);PlayerPrefs.Save();
                confirmed=true;previewClip=-1;if(creation)creation.Close();
            }
            GUILayout.EndVertical();GUILayout.EndHorizontal();GUILayout.EndArea();
        }
        int Swatches(int selected)
        {
            for(int i=0;i<7;i+=3){GUILayout.BeginHorizontal();
                for(int j=i;j<Mathf.Min(i+3,7);j++){var old=GUI.backgroundColor;GUI.backgroundColor=CharacterAppearance.Tint(j);
                    if(GUILayout.Button((j==selected?"✓ ":"")+CharacterAppearance.Colors[j],GUILayout.Height(25)))selected=j;GUI.backgroundColor=old;}
                GUILayout.EndHorizontal();}
            return selected;
        }
        void Init()
        {
            if(panel!=null)return;
            pixel=new Texture2D(1,1);pixel.SetPixel(0,0,Color.white);pixel.Apply();
            panel=new GUIStyle(GUI.skin.box){padding=new RectOffset(14,14,12,12)};
            heading=new GUIStyle(GUI.skin.label){fontSize=22,fontStyle=FontStyle.Bold};
            body=new GUIStyle(GUI.skin.label){fontSize=13,wordWrap=true};
            barText=new GUIStyle(GUI.skin.label){fontSize=12,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
        }
        void OnDestroy(){if(pixel)Destroy(pixel);}
        void Bar(string name,float val,Color color)
        {
            var r=GUILayoutUtility.GetRect(200,20);
            var old=GUI.color;GUI.color=new Color(.14f,.17f,.18f);GUI.DrawTexture(r,pixel);
            GUI.color=color;GUI.DrawTexture(new Rect(r.x,r.y,r.width*Mathf.Clamp01(val/100),r.height),pixel);
            GUI.color=old;GUI.Label(r,$"{name}  {val:0}%",barText);
        }
        void GameOver(PlayerSurvival p)
        {
            var old=GUI.color;GUI.color=new Color(.025f,.03f,.035f,.88f);
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),pixel);GUI.color=old;
            float w=Mathf.Min(440,Screen.width-24),height=220;
            GUILayout.BeginArea(new Rect((Screen.width-w)/2,(Screen.height-height)/2,w,height),panel);
            GUILayout.Label("GAME OVER",heading);
            GUILayout.Label(p.Hunger.Value<=0||p.Thirst.Value<=0?"Du hast nicht überlebt. Hunger oder Durst waren kritisch.":"Du hast nicht überlebt.",body);
            GUILayout.Space(10);
            if(GUILayout.Button("Neu starten",GUILayout.Height(42)))p.RestartRpc();
            GUILayout.Label("Neuer Charakter am Startpunkt. Die Welt und andere Spieler bleiben bestehen.",body);
            if(GUILayout.Button("Verbindung trennen",GUILayout.Height(30)))session.Stop();
            GUILayout.EndArea();
        }
        void DrawSupplyMarker(SupplyPoint point,float distance)
        {
            if(distance>35||!TacticalCamera.Instance||!TacticalCamera.Instance.TryGetComponent<Camera>(out var camera))return;
            var screen=camera.WorldToScreenPoint(point.transform.position+Vector3.up*1.1f);
            if(screen.z<=0||screen.x<0||screen.x>Screen.width||screen.y<0||screen.y>Screen.height)return;
            var old=GUI.color;GUI.color=new Color(1,.75f,.30f);
            GUI.Label(new Rect(screen.x-60,Screen.height-screen.y-18,120,23),$"Vorräte {distance:0} m",barText);GUI.color=old;
        }
        void OnGUI()
        {
            if(!session||!session.manager)return;Init();
            var n=session.manager;
            if(!n.IsListening)
            {
                if(!confirmed){Creation();return;}
                float w=Mathf.Min(390,Screen.width-24);
                GUILayout.BeginArea(new Rect((Screen.width-w)/2,Mathf.Max(12,(Screen.height-390)/2),w,390),panel);
                GUILayout.Label("incubationProtocol",heading);GUILayout.Label("URBAN SURVIVAL  /  v0.4",body);
                GUILayout.Space(10);GUILayout.Label("Spielerprofil");session.ProfileName=GUILayout.TextField(session.ProfileName,24);
                GUILayout.Label("Host-IP (für Beitritt)");session.Address=GUILayout.TextField(session.Address,128);
                GUILayout.Label("UDP-Port");session.Port=GUILayout.TextField(session.Port,5);
                GUILayout.Space(8);
                if(GUILayout.Button("Welt hosten",GUILayout.Height(32)))session.Begin(true);
                if(GUILayout.Button("Welt beitreten",GUILayout.Height(32)))session.Begin(false);
                if(GUILayout.Button("Charakter ändern"))confirmed=false;
                GUILayout.Label(session.Status,body);GUILayout.EndArea();return;
            }
            var obj=n.LocalClient?.PlayerObject;
            if(obj&&obj.TryGetComponent<PlayerSurvival>(out var deadPlayer)&&deadPlayer.IsDead){GameOver(deadPlayer);return;}
            GUILayout.BeginArea(new Rect(12,12,270,550),panel);
            GUILayout.Label(n.IsHost?"incubation / HOST":"incubation / CLIENT",heading);
            float hour=session.Hours.Value;
            GUILayout.Label($"Tagzeit  {(int)hour:00}:{(int)((hour%1)*60):00}  ·  Chunks {WorldStreamer.Instance.LoadedCount}",body);
            if(n.IsServer&&GUILayout.Button(session.IsDay?"Auf Nacht umschalten":"Auf Tag umschalten"))session.ToggleDayNight();
            var zombies=ZombieDirector.Instance;
            GUILayout.Label(zombies?$"Zombies im Umkreis: {zombies.LocalCount} ({zombies.ViewRadius:0} m)": "Zombie-System nicht eingerichtet",body);
            if(zombies&&(n.IsServer||zombies.Status.Contains("fehlt")||zombies.Status.Contains("spät")||zombies.Status.Contains("unvollständig")))GUILayout.Label(zombies.Status,body);
            if(obj && obj.TryGetComponent<PlayerSurvival>(out var p))
            {
                Bar("Gesundheit",p.Health.Value,new Color(.43f,.64f,.40f));
                Bar("Sättigung",p.Hunger.Value,new Color(.78f,.48f,.20f));
                Bar("Hydration",p.Thirst.Value,new Color(.23f,.53f,.76f));
                GUILayout.Label($"Inventar: Schrott {p.Scrap.Value}",body);
                if(GUILayout.Button($"Essen ({p.Food.Value})"))p.ConsumeRpc(0);
                if(GUILayout.Button($"Trinken ({p.Water.Value})"))p.ConsumeRpc(1);
                if(p.TryGetComponent<PlayerCombat>(out var combat))
                {
                    GUILayout.Label(combat.IsGun?(PlayerCombat.UnlimitedAmmo?$"{combat.WeaponName}   ∞ Munition":$"{combat.WeaponName}   {combat.CurrentRounds} / {combat.CurrentReserve}"):combat.WeaponName,body);
                    if(combat.IsGun&&!PlayerCombat.UnlimitedAmmo&&GUILayout.Button(combat.Reloading.Value?"Lade nach ...":"Nachladen (R)"))combat.ReloadRpc();
                    GUILayout.Label("1–4 Waffen · LMB Aktion · RMB Zielen / Messer 2",body);
                }
                var s=SupplyPoint.Nearest(p.transform.position);
                if(s)
                {
                    if(GUILayout.Button($"F – Vorräte: +{s.food} Essen / +{s.water} Wasser"))p.InteractRpc();
                    GUILayout.Label($"Nachfüllen alle {PlayerSurvival.SupplyCooldown:0} s möglich",body);
                }
                else
                {
                    var nearby=SupplyPoint.Nearest(p.transform.position,100);
                    if(nearby)
                    {
                        var delta=nearby.transform.position-p.transform.position;
                        string[] directions={"N","NO","O","SO","S","SW","W","NW"};
                        int octant=Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360)/45)%8;
                        GUILayout.Label($"Vorräte: {delta.magnitude:0} m · {directions[octant]} (orange Kiste)",body);
                    }
                    else GUILayout.Label("Keine Vorräte innerhalb von 100 m",body);
                }
                GUILayout.Label("WASD · Shift Sprint · Strg Ducken · Space Sprung · G Geste · Rad Zoom",body);
            }
            else GUILayout.Label(session.Status,body);
            if(n.IsServer&&GUILayout.Button("Jetzt speichern"))session.SaveNow();
            if(GUILayout.Button("Verbindung trennen"))session.Stop();
            GUILayout.EndArea();
            if(obj&&obj.TryGetComponent<PlayerSurvival>(out var alive))
            {
                var marker=SupplyPoint.Nearest(alive.transform.position,35);
                if(marker)DrawSupplyMarker(marker,Vector3.Distance(marker.transform.position,alive.transform.position));
            }
            if(obj&&obj.TryGetComponent<PlayerCombat>(out var equipment))
            {
                float width=Mathf.Min(Screen.width-24,770);
                GUILayout.BeginArea(new Rect((Screen.width-width)/2,Screen.height-68,width,58),panel);
                GUILayout.BeginHorizontal();
                for(int i=0;i<4;i++)
                {
                    int slot=i;var old=GUI.color;GUI.color=i==equipment.Equipped.Value?new Color(.6f,.87f,.62f):i>=equipment.weapons.Length?Color.gray:Color.white;
                    if(GUILayout.Button($"{(i+1)%10}  {PlayerCombat.Names[i]}",GUILayout.Height(32))&&slot<equipment.weapons.Length)equipment.SelectSlot(slot);
                    GUI.color=old;
                }
                GUILayout.EndHorizontal();GUILayout.EndArea();
            }
            if(n.LocalClient?.PlayerObject && !ControlInput.PointerOverHud)
            {
                var cursor=ControlInput.MousePosition;var r=new Rect(cursor.x-8,Screen.height-cursor.y-8,16,16);
                var old=GUI.color;GUI.color=new Color(.9f,.93f,.88f,.85f);
                GUI.DrawTexture(new Rect(r.x+7,r.y,2,5),pixel);GUI.DrawTexture(new Rect(r.x+7,r.y+11,2,5),pixel);
                GUI.DrawTexture(new Rect(r.x,r.y+7,5,2),pixel);GUI.DrawTexture(new Rect(r.x+11,r.y+7,5,2),pixel);GUI.color=old;
            }
        }
    }
}
