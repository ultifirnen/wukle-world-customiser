using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    ConfigEntry<bool> hudOn,hudGrip,hudZone,hudFps;
    ConfigEntry<float> hudX,hudY,hudScale,hudOpacity;
    ConfigEntryBase[] hudSettings;
    int hudFrames;
    float hudSeconds;
    string hudRate;

    void BindHud()
    {
        hudOn=Config.Bind("HUD","Enabled",false,"Show the run overlay");
        hudGrip=Config.Bind("HUD","Grip",true,"Grip strength for each hand");
        hudZone=Config.Bind("HUD","Zone",true,"Show region name");
        hudFps=Config.Bind("HUD","FPS",false,"Frame rate over the last half second");
        hudX=Range("HUD","X",0,0,1);
        hudY=Range("HUD","Y",0,0,1);
        hudScale=Range("HUD","Scale",1,.7f,1.6f);
        hudOpacity=Range("HUD","Opacity",.9f,.2f,1);
        // Keep placement and visibility independent of imported world palettes.
        hudSettings=new ConfigEntryBase[]{hudOn,hudGrip,hudZone,hudFps,hudX,hudY,hudScale,hudOpacity};
    }

    bool HudVisible()
    {
        return hudOn.Value && active.Value && inRun && !open && actor && Application.isFocused;
    }

    void TickHud()
    {
        if(!hudFps.Value || !HudVisible())
        {
            hudFrames=0; hudSeconds=0; hudRate=null;
            return;
        }
        hudFrames++;
        hudSeconds+=Time.unscaledDeltaTime;
        if(hudSeconds<.5f) return;
        hudRate=Mathf.RoundToInt(hudFrames/hudSeconds)+" FPS";
        hudFrames=0; hudSeconds=0;
    }

    float HandEnergy(int i)
    {
        if(actor.hands==null || i>=actor.hands.Length || actor.hands[i]==null) return -1;
        float value=actor.hands[i].GetGripStrengthPercent();
        return float.IsNaN(value) || float.IsInfinity(value)?-1:Mathf.Clamp01(value);
    }

    void GripBar(float x,float y,string label,float level)
    {
        Text(x,y,16,label,ink,12);
        Fill(new Rect(x+18,y+11,80,6),surface,3);
        if(level<0) return;
        Color color=Color.Lerp(new Color(1,.41f,.28f),accent,Mathf.SmoothStep(0,1,level*3));
        Fill(new Rect(x+18,y+11,80*level,6),color,3);
    }

    float HudWidth { get { return hudGrip.Value || hudZone.Value?232:90; } }
    float HudHeight { get { return hudGrip.Value && (hudZone.Value || hudFps.Value)?64:38; } }

    void HudContents(float x,float y,bool preview)
    {
        Color old=GUI.color;
        try
        {
            GUI.color=new Color(old.r,old.g,old.b,old.a*hudOpacity.Value);
            Fill(new Rect(x,y,HudWidth,HudHeight),back,9);
            if(hudZone.Value)
                Text(x+12,y+5,hudFps.Value?136:208,preview && !inRun?"Название зоны":regionLabel,ink,13);
            if(hudFps.Value)
                Text(x+HudWidth-82,y+5,74,preview?"120 FPS":hudRate??"— FPS",accent,12,true,true);
            if(hudGrip.Value)
            {
                float row=y+HudHeight-33;
                GripBar(x+12,row,"Л",preview?.82f:HandEnergy(0));
                GripBar(x+122,row,"П",preview?.24f:HandEnergy(1));
            }
        }
        finally { GUI.color=old; }
    }

    void DrawHud()
    {
        if(!HudVisible() || !(hudGrip.Value || hudZone.Value || hudFps.Value)) return;
        float scale=Mathf.Min(hudScale.Value*Mathf.Clamp(Screen.height/1080f,.9f,2),
            Mathf.Min((Screen.width-32)/HudWidth,(Screen.height-32)/HudHeight));
        if(scale<=0) return;
        float x=16+(Screen.width-32-HudWidth*scale)*hudX.Value;
        float y=16+(Screen.height-32-HudHeight*scale)*hudY.Value;
        Matrix4x4 old=GUI.matrix;
        try
        {
            GUI.matrix=Matrix4x4.TRS(new Vector3(Mathf.Round(x),Mathf.Round(y),0),Quaternion.identity,new Vector3(scale,scale,1));
            HudContents(0,0,false);
        }
        finally { GUI.matrix=old; }
    }

    void HudPanel()
    {
        card=24;
        Text(0,0,250,"HUD забега",ink,18,false,true);
        hudOn.Value=Toggle(314,5,hudOn.Value);
        Text(231,1,80,"Показать",ink,13);
        Fill(new Rect(0,47,416,88),surface,10);
        if(hudGrip.Value || hudFps.Value || hudZone.Value)
            HudContents((416-HudWidth)/2,91-HudHeight/2,true);
        else Text(0,77,416,"Выбери хотя бы один показатель",ink,13,true);
        GUI.BeginGroup(new Rect(168,151,248,218));
        hudScale.Value=Bar(0,"Масштаб",hudScale.Value,.7f,1.6f);
        hudOpacity.Value=Bar(54,"Непрозрачность",hudOpacity.Value,.2f,1);
        hudX.Value=Bar(108,"По горизонтали",hudX.Value,0,1);
        hudY.Value=Bar(162,"По вертикали",hudY.Value,0,1);
        GUI.EndGroup();
        Text(0,151,105,"Хват рук",ink,13);
        hudGrip.Value=Toggle(112,155,hudGrip.Value);
        Text(0,192,105,"Зона",ink,13);
        hudZone.Value=Toggle(112,196,hudZone.Value);
        Text(0,233,105,"FPS",ink,13);
        hudFps.Value=Toggle(112,237,hudFps.Value);
        if(Button(0,289,148,"Сброс HUD"))
            foreach(var setting in hudSettings) setting.BoxedValue=setting.DefaultValue;
        Text(0,333,166,!active.Value?"Включи мод":hudOn.Value?"Виден в забеге":"HUD выключен",muted,12);
        card=22;
    }
}
