using BepInEx.Configuration;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    static readonly int[] layout={0,1,7,3,4,5,9,10,2,6,11,8};
    static readonly string[] groups={"Мир","Руки","Эффекты","Стиль"};
    static readonly string[] names={"Туман","Освещение","Частицы","Позиция XYZ","Bloom знака","Контур рук","Окружение","Дождь","Интерфейс","Погода","Лучи света","Формат экрана"};
    static readonly string[] keywords={"fog rgb density","light tint свет яркость","snow particles снег пепел звёзды светлячки 3d","rho ρ пентаграмма пентаграммы сигил браслет запястья смещение положение позиция xyz камера наклон диагональ pitch поворот влево вправо угол yaw вращение","glow свечение ореол пульс","glow rgb свечение рук","region environment зоны профили","rain core ливень","menu меню анимации тема hud худ хват fps кадры зона","weather туман ветер динамика молнии гроза вспышки","shafts объёмные свет лучи","aspect ratio аспект аспексрэйто растяжение экран разрешение fov 4:3 16:9 5:4 21:9"};
    bool particleDetails;
    int positionTarget;
    static readonly string[] modes={"Снег","Пепел","Звёзды","Светлячки"};
    static readonly string[] zoneNames={"Общие цвета","Лёд","Янтарь","Сумерки","Свои цвета"};
    static readonly Color ink=new Color(.94f,.96f,.99f),muted=new Color(.65f,.7f,.76f),
        surface=new Color(.15f,.18f,.22f),back=new Color(.046f,.059f,.079f),
        tile=new Color(.083f,.102f,.132f),mint=new Color(.43f,.88f,.76f);
    Color accent
    {
        get
        {
            Color c=menuTint.Value;
            c.a=1;
            return c.grayscale<.63f?Color.Lerp(c,Color.white,(.63f-c.grayscale)/(1-c.grayscale)):c;
        }
    }
    readonly System.Collections.Generic.Dictionary<int,float> tweens=new System.Collections.Generic.Dictionary<int,float>();
    readonly int[] matches=new int[12];
    readonly ConfigEntry<KeyCode>[] keys=new ConfigEntry<KeyCode>[12];
    ConfigEntry<bool>[] toggles;
    int group,page,drag,card,modal=-1,bindIndex=-1;
    float opened,tabAt,hue,sat,val,painted=-1;
    Vector2 uiMouse;
    bool centered;
    string query="",hex="",notice="";
    ConfigEntry<Color> picking;
    Texture2D palette,spectrum;
    GUIStyle font,inputStyle;

    void BindMenu()
    {
        toggles=new[]{fog,light,particles,wrist,wristGlow,ornament,regional,rain,customTitle,weather,shafts,stretchView};
        for(int i=0;i<keys.Length;i++) keys[i]=Config.Bind("Keys",i==3?"Bracelets":i==4?"BraceletGlow":i==7?"Rain":i==9?"Weather":i==10?"Shafts":i==11?"Aspect":"Module"+i,KeyCode.None,names[i]);
    }

    void Edited(int module)
    {
        if(module==0 || module==1)
        {
            if(UseZone) regional.Value=false;
            if(module==1 && picking==tint) filter.Value=true;
            if(module==0 && (picking==upper || picking==lower)) rainbow.Value=false;
        }
        if(module==4) wrist.Value=true;
        toggles[module].Value=true;
    }

    void ChangeColor(Color c)
    {
        picking.Value=c;
        if(picking==upper || picking==lower) Edited(0);
        else if(picking==tint) Edited(1);
        else if(picking==particleColor) Edited(2);
        else if(picking==artColor) Edited(5);
        else if(picking==runeEnd) { runeGradient.Value=true; Edited(3); }
        else if(picking==wristTint) Edited(3);
        else if(picking==rainTint) Edited(7);
        else if(picking==rayTint) Edited(10);
    }

    void Dismiss()
    {
        modal=-1; bindIndex=-1; drag=0; picking=null;
        GUI.FocusControl(null);
    }
    void OnGUI()
    {
        Event e=Event.current;
        uiMouse=new Vector2(e.mousePosition.x,Screen.height-e.mousePosition.y);
        if(e.type==EventType.KeyDown && e.keyCode!=KeyCode.None)
        {
            var key=e.keyCode;
            if(open && bindIndex>=0)
            {
                if(key!=KeyCode.Escape && key!=KeyCode.RightShift && key!=KeyCode.F8)
                {
                    for(int i=0;i<keys.Length;i++) if(keys[i].Value==key) keys[i].Value=KeyCode.None;
                    keys[bindIndex].Value=key==KeyCode.Backspace || key==KeyCode.Delete?KeyCode.None:key;
                }
                Dismiss(); e.Use();
            }
            else if(open && key==KeyCode.Escape && modal>=0) { Dismiss(); e.Use(); }
            else if(key==KeyCode.F8 || key==KeyCode.RightShift || (open && key==KeyCode.Escape))
            {
                if(open) { Dismiss(); Close(); }
                else
                {
                    cursor=Cursor.lockState; visible=Cursor.visible; open=true;
                    opened=tabAt=Time.realtimeSinceStartup;
                    notice=query=""; page=0; Dismiss();
                }
                e.Use();
            }
            else if(!open && active.Value && inRun)
                for(int i=0;i<keys.Length;i++) if(keys[i].Value==key)
                { toggles[i].Value=!toggles[i].Value; Config.Save(); e.Use(); break; }
        }
        if(!open) { if(e.type==EventType.Repaint) DrawHud(); return; }
        if(e.rawType==EventType.MouseUp) drag=0;
        float scale=Mathf.Min(Mathf.Clamp(Screen.height/1080f,1f,1.25f),Mathf.Min(Screen.width/(panel.width+24),Screen.height/(panel.height+24)));
        if(scale<=0) return;
        if(!centered)
        {
            panel.center=new Vector2(Screen.width,Screen.height)*(.5f/scale);
            centered=true;
        }
        panel.x=Mathf.Clamp(panel.x,0,Screen.width/scale-panel.width);
        panel.y=Mathf.Clamp(panel.y,0,Screen.height/scale-panel.height);
        Matrix4x4 old=GUI.matrix;
        Color prev=GUI.color;
        try
        {
            float intro=Ease(opened);
            float zoom=.96f+.04f*intro;
            Vector2 shift=panel.center*(1-zoom)+Vector2.up*(1-intro)*14;
            GUI.matrix=Matrix4x4.TRS(new Vector3(shift.x*scale,shift.y*scale,0),Quaternion.identity,new Vector3(scale*zoom,scale*zoom,1));
            GUI.color=new Color(1,1,1,intro);
            panel=GUI.Window(GetInstanceID(),panel,Draw,"",GUIStyle.none);
        }
        finally { GUI.matrix=old; GUI.color=prev; }
    }

    float Ease(float start)
    {
        return motion.Value==0?1:Mathf.SmoothStep(0,1,(Time.realtimeSinceStartup-start)*5.5f*motion.Value);
    }
    float Tween(int key,bool enabled)
    {
        float value,target=enabled?1:0;
        if(!tweens.TryGetValue(key,out value)) value=target;
        if(Event.current.type==EventType.Repaint)
            tweens[key]=value=motion.Value==0?target:Mathf.MoveTowards(value,target,Time.unscaledDeltaTime*10*motion.Value);
        return Mathf.SmoothStep(0,1,value);
    }
    static void Fill(Rect r,Color color,float radius=0)
    {
        if(Event.current.type!=EventType.Repaint || r.width<=0 || r.height<=0) return;
        GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0f,radius);
    }
    void Text(float x,float y,float w,string str,Color color,int px=14,bool center=false,bool bold=false)
    {
        if(font==null) { font=new GUIStyle(GUI.skin.label); font.padding=new RectOffset(0,0,0,0); font.clipping=TextClipping.Clip; }
        font.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        font.fontSize=px;
        font.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        font.normal.textColor=color;
        GUI.Label(new Rect(x,y,w,28),str,font);
    }
    string InputBox(Rect r,string value,int max)
    {
        if(inputStyle==null)
        {
            inputStyle=new GUIStyle(GUIStyle.none);
            inputStyle.fontSize=14; inputStyle.alignment=TextAnchor.MiddleLeft;
            inputStyle.normal.textColor=inputStyle.focused.textColor=ink;
            inputStyle.clipping=TextClipping.Clip;
        }
        return GUI.TextField(r,value,max,inputStyle);
    }
    bool Button(float x,float y,float w,string label,bool selected=false)
    {
        Rect r=new Rect(x,y,w,32);
        float hot=Tween(card*1000000+(int)x*1000+(int)y,r.Contains(Event.current.mousePosition));
        Color bg=selected?accent:Color.Lerp(surface,new Color(.22f,.26f,.27f),hot);
        Fill(r,bg,7);
        Text(x,y+2,w,label,selected && bg.grayscale>.56f?back:ink,13,true,selected);
        return GUI.Button(r,GUIContent.none,GUIStyle.none);
    }
    bool Toggle(float x,float y,bool on)
    {
        float p=Tween(-10000000-card*1000-(int)y,on);
        Fill(new Rect(x,y,36,21),Color.Lerp(surface,accent,p),11);
        Fill(new Rect(x+3+p*15,y+3,15,15),Color.Lerp(ink,back,p),8);
        return GUI.Button(new Rect(x-3,y-4,42,29),GUIContent.none,GUIStyle.none)?!on:on;
    }
    bool Switch(int y,string label,bool on)
    {
        Text(15,y,176,label,ink,13);
        return Toggle(197,y+4,on);
    }
    bool Scrub(int key,Rect rect)
    {
        Event e=Event.current;
        if(!GUI.enabled) return false;
        if(e.type==EventType.MouseDown && e.button==0 && rect.Contains(e.mousePosition)) drag=key;
        if(drag!=key || (e.type!=EventType.MouseDown && e.type!=EventType.MouseDrag)) return false;
        e.Use(); return true;
    }
    float Bar(int y,string label,float value,float lo,float hi,bool integer=false)
    {
        bool compact=card==3 && modal<0;
        int track=y+(compact?24:30);
        Rect r=new Rect(15,track-8,218,compact?17:19);
        if(Scrub(1000+card*500+y,r))
        {
            value=Mathf.Lerp(lo,hi,(Event.current.mousePosition.x-r.x)/r.width);
            if(card==3 && lo==-hi && Mathf.Abs(value)<hi*(hi==180?.009f:.025f)) value=0;
            if(compact && integer) value=Mathf.Round(value);
            if(card==23) traces.Value=true;
            else if(card!=8 && card!=24) Edited(card);
        }
        float f=Mathf.InverseLerp(lo,hi,value);
        Text(15,compact?y-4:y,153,label,ink,13);
        Text(174,compact?y-4:y,59,value.ToString(integer?"0":"0.00"),accent,13,true);
        Fill(new Rect(15,track,218,3),surface,2);
        Fill(new Rect(15,track,218*f,3),accent,2);
        Fill(new Rect(9+218*f,track-5,13,13),back,7);
        Fill(new Rect(11+218*f,track-3,9,9),accent,5);
        return value;
    }
    void Swatch(int y,string label,ConfigEntry<Color> entry)
    {
        Rect r=new Rect(15,y,218,32);
        Fill(r,surface,7);
        Text(25,y+2,120,label,ink,13);
        Text(143,y+2,65,"#"+ColorUtility.ToHtmlStringRGB(entry.Value),muted,11);
        Fill(new Rect(208,y+7,18,18),entry.Value,5);
        if(GUI.Button(r,GUIContent.none,GUIStyle.none))
        {
            picking=entry; modal=1;
            Color.RGBToHSV(entry.Value,out hue,out sat,out val);
            hex=ColorUtility.ToHtmlStringRGB(entry.Value); drag=0;
        }
    }
    void Picker()
    {
        Text(0,0,350,"Палитра",ink,20,false,true);
        if(!palette)
        {
            palette=new Texture2D(96,48,TextureFormat.RGBA32,false);
            spectrum=new Texture2D(1,96,TextureFormat.RGBA32,false);
            palette.wrapMode=spectrum.wrapMode=TextureWrapMode.Clamp;
            for(int j=0;j<96;j++) spectrum.SetPixel(0,j,Color.HSVToRGB(1-j/95f,1,1));
            spectrum.Apply(); painted=-1;
        }
        Rect sv=new Rect(0,58,368,208),strip=new Rect(385,58,30,208);
        Vector2 m=Event.current.mousePosition;
        bool edit=Scrub(1,sv);
        if(edit) { sat=Mathf.Clamp01(m.x/sv.width); val=1-Mathf.Clamp01((m.y-sv.y)/sv.height); }
        if(Scrub(2,strip)) { hue=Mathf.Clamp01((m.y-strip.y)/strip.height); edit=true; }
        if(edit) { ChangeColor(Color.HSVToRGB(hue,sat,val)); hex=ColorUtility.ToHtmlStringRGB(picking.Value); }
        if(painted!=hue)
        {
            for(int i=0;i<96;i++) for(int j=0;j<48;j++)
                palette.SetPixel(i,j,Color.HSVToRGB(hue,i/95f,j/47f));
            palette.Apply(); painted=hue;
        }
        GUI.DrawTexture(sv,palette); GUI.DrawTexture(strip,spectrum);
        float x=sat*sv.width,y=sv.y+(1-val)*sv.height;
        Fill(new Rect(x-6,y-6,12,12),Color.white,6);
        Fill(new Rect(x-4,y-4,8,8),picking.Value,4);
        Fill(new Rect(382,strip.y+strip.height*hue-1,36,3),Color.white);
        Fill(new Rect(0,294,128,42),picking.Value,8);
        Fill(new Rect(144,294,128,42),surface,8);
        Text(152,301,19,"#",muted);
        string input=InputBox(new Rect(170,299,98,32),hex,7);
        if(input!=hex)
        {
            hex=input;
            Color parsed;
            string code=hex.TrimStart('#');
            if(code.Length==6 && ColorUtility.TryParseHtmlString("#"+code,out parsed))
            { ChangeColor(parsed); Color.RGBToHSV(parsed,out hue,out sat,out val); }
        }
        if(Button(286,299,128,"Готово",true)) Dismiss();
    }

    void Card(int id,int column)
    {
        card=id;
        float enter=Ease(tabAt+.028f*column);
        Rect r=new Rect(18+260*column,62+6*(1-enter),248,326);
        float level=Tween(-2200-id,toggles[id].Value);
        Fill(r,Color.Lerp(surface,accent,.24f*level),13);
        Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),tile,12);
        GUI.BeginGroup(r);
        Fill(new Rect(14,15,3,16),Color.Lerp(surface,accent,level),2);
        Text(24,9,124,names[id],ink,14,false,true);
        string key=keys[id].Value==KeyCode.None?"···":keys[id].Value.ToString();
        Fill(new Rect(150,11,36,24),back,6);
        if(Link(146,8,43,key)) { bindIndex=id; modal=2; }
        toggles[id].Value=Toggle(197,13,toggles[id].Value);
        Fill(new Rect(15,46,218,1),surface);
        switch(id)
        {
            case 0:
                density.Value=Bar(56,"Плотность",density.Value,0,3);
                Swatch(111,"Верхний цвет",upper);
                Swatch(150,"Нижний цвет",lower);
                bool cycling=Switch(197,"Переливание RGB",rainbow.Value && !UseZone);
                if(cycling!=(rainbow.Value && !UseZone)) { Edited(0); rainbow.Value=cycling; }
                speed.Value=Bar(236,"Скорость",speed.Value,.01f,.5f);
                if(UseZone) Hint("Активна палитра зоны");
                break;
            case 1:
                brightness.Value=Bar(56,"Яркость",brightness.Value,0,2);
                Swatch(111,"Оттенок",tint);
                bool screen=Switch(158,"Фильтр всей сцены",filter.Value || UseZone);
                if(screen!=(filter.Value || UseZone)) { Edited(1); filter.Value=screen; }
                if(Button(15,211,218,"Нейтральный свет")) { Edited(1); brightness.Value=1; tint.Value=Color.white; }
                if(UseZone || shaderMissing) Hint(UseZone?"Активна палитра зоны":"Фильтр недоступен");
                break;
            case 2:
                if(particleDetails)
                {
                    solid.Value=Switch(58,"3D-частицы",solid.Value);
                    radiance.Value=Bar(102,"Ореол частиц",radiance.Value,0,6);
                    spread.Value=Bar(150,"Радиус",spread.Value,1,9);
                    Swatch(211,"Цвет частиц",particleColor);
                }
                else
                {
                    for(int i=0;i<4;i++) if(Button(15+112*(i%2),55+36*(i/2),106,modes[i],kind.Value==i)) { kind.Value=i; Edited(2); }
                    amount.Value=Mathf.RoundToInt(Bar(128,"Количество",amount.Value,10,600,true));
                    size.Value=Bar(174,"Размер",size.Value,.02f,.35f);
                    drift.Value=Bar(220,"Скорость",drift.Value,0,3);
                }
                if(Button(15,278,218,particleDetails?"Назад":"Цвет, 3D и ореол")) particleDetails=!particleDetails;
                break;
            case 3:
                if(Button(15,49,68,"Обе",positionTarget==0)) positionTarget=0;
                if(Button(90,49,68,"Левая",positionTarget==1)) positionTarget=1;
                if(Button(165,49,68,"Правая",positionTarget==2)) positionTarget=2;
                int target=positionTarget;
                placement[target,0].Value=Bar(84,target==0?"X · Расстояние":"X · Вправо",placement[target,0].Value,-1,1);
                placement[target,1].Value=Bar(118,"Y · Высота",placement[target,1].Value,-1,1);
                placement[target,2].Value=Bar(152,"Z · Глубина",placement[target,2].Value,-1,1);
                placement[target,3].Value=Bar(186,"Назад ↑ / Вперёд ↓",placement[target,3].Value,-1,1);
                placement[target,4].Value=Bar(220,"Наклон знака, °",placement[target,4].Value,-60,60,true);
                placement[target,5].Value=Bar(254,"Поворот по Y, °",placement[target,5].Value,-180,180,true);
                if(Button(15,290,106,target==0?"Сброс всех":"Сброс"))
                {
                    for(int i=0;i<3;i++) if(target==0 || target==i)
                        for(int j=0;j<placement.GetLength(1);j++) placement[i,j].Value=0;
                    if(target==0) wristOffset.Value=.16f;
                }
                if(Button(127,290,106,"Вид знака")) { drag=0; modal=4; }
                break;
            case 4:
                wristPower.Value=Bar(56,"Яркость",wristPower.Value,0,1);
                wristHalo.Value=Bar(110,"Ореол",wristHalo.Value,0,1);
                wristPulse.Value=Bar(164,"Пульсация",wristPulse.Value,0,3);
                if(Button(15,231,218,"Знаки и следы")) { drag=0; modal=4; }
                Hint(wrist.Value?"Локальное свечение":"Знаки выключены");
                break;
            case 5:
                if(Button(15,59,80,"Контур",style.Value==0)) { style.Value=0; Edited(5); }
                if(Button(101,59,72,"Пульс",style.Value==1)) { style.Value=1; Edited(5); }
                if(Button(179,59,54,"RGB",style.Value==2)) { style.Value=2; Edited(5); }
                artRadius.Value=Bar(101,"Толщина",artRadius.Value,.25f,1.7f);
                artPower.Value=Bar(155,"Свечение",artPower.Value,.1f,5);
                artSpeed.Value=Bar(209,"Скорость",artSpeed.Value,0,3);
                Swatch(270,"Цвет контура",artColor);
                break;
            case 6:
                Text(15,51,218,regionLabel,muted,13);
                bool prior=GUI.enabled;
                GUI.enabled=prior && region && zoneChoice!=null;
                for(int i=0;i<5;i++)
                {
                    int zx=i==0?15:15+112*((i-1)%2);
                    int zy=i==0?83:120+37*((i-1)/2);
                    if(Button(zx,zy,i==0?218:106,zoneNames[i],(regional.Value?ZoneIndex:0)==i))
                    { zoneChoice.Value=i; regional.Value=true; if(i!=0) fog.Value=light.Value=true; }
                    if(i>=1 && i<=3)
                    {
                        Fill(new Rect(zx+6,zy+9,4,7),themes[i-1].top,1);
                        Fill(new Rect(zx+6,zy+16,4,7),themes[i-1].bottom,1);
                    }
                }
                GUI.enabled=prior;
                fadeSeconds.Value=Bar(200,"Переход, с",fadeSeconds.Value,0,8);
                GUI.enabled=prior && region && zoneChoice!=null;
                if(Button(15,264,218,"Запомнить свет и туман")) SaveZone();
                GUI.enabled=prior;
                break;
            case 7:
                rainAmount.Value=Bar(55,"Плотность",rainAmount.Value,30,480,true);
                rainSpeed.Value=Bar(102,"Скорость",rainSpeed.Value,5,24);
                rainLength.Value=Bar(149,"Длина капли",rainLength.Value,.08f,.75f);
                rainWind.Value=Bar(196,"Ветер",rainWind.Value,-5,5);
                Swatch(248,"Цвет дождя",rainTint);
                Hint(!active.Value?"Включи мод":!rain.Value?"Дождь выключен":!inRun?"Появится в забеге":nativeRain?"Текстура дождя из игры":"Дождь включён");
                break;
            case 9:
                weatherCycle.Value=Bar(52,"Цикл, с",weatherCycle.Value,15,180,true);
                stormStrength.Value=Bar(99,"Изменчивость",stormStrength.Value,0,1);
                bool flashes=Switch(147,"Молнии",lightning.Value);
                if(flashes!=lightning.Value) { lightning.Value=flashes; if(flashes) Edited(9); }
                flashStrength.Value=Bar(184,"Яркость вспышки",flashStrength.Value,0,1);
                flashDelay.Value=Bar(232,"Интервал, с",flashDelay.Value,10,90,true);
                if(!active.Value || !playerReady) Hint("Проверка доступна в забеге");
                else if(!weather.Value || !lightning.Value) Hint("Включи погоду и молнии");
                else if(flashStrength.Value<=0) Hint("Яркость вспышки на нуле");
                else
                {
                    if(Button(15,283,114,"Проверить",true)) { stormClock.Preview(); Dismiss(); Close(); }
                    Text(133,285,100,"Через "+Mathf.CeilToInt(stormClock.Remaining(flashDelay.Value))+" с",muted,12,true);
                }
                break;
            case 10:
                Swatch(56,"Цвет лучей",rayTint);
                rayPower.Value=Bar(98,"Яркость",rayPower.Value,0,1);
                rayWidth.Value=Bar(144,"Ширина",rayWidth.Value,.4f,3);
                rayLength.Value=Bar(190,"Длина",rayLength.Value,3,16);
                raySlant.Value=Bar(236,"Наклон, °",raySlant.Value,-50,50,true);
                Hint(shaftReady && shaftCount==0?"Нет поверхности над лучом":"Свет сверху сквозь пыль");
                break;
            case 11:
                for(int i=0;i<ratios.Length;i++)
                {
                    if(Button(15+(i%3)*75,58+(i/3)*37,68,formats[i],stretchView.Value && Mathf.Abs(viewRatio.Value-ratios[i])<.001f))
                    { viewRatio.Value=ratios[i]; Edited(11); }
                }
                if(Button(165,95,68,"Авто",!stretchView.Value)) stretchView.Value=false;
                viewRatio.Value=Bar(143,"Свой формат",viewRatio.Value,1,2.6f);
                float native=(float)Screen.width/Mathf.Max(1,Screen.height);
                var fit=FrustumScale(native,stretchView.Value?viewRatio.Value:native);
                Fill(new Rect(15,203,218,72),back,7);
                float preview=Mathf.Min(102,58*native),ph=preview/native;
                Fill(new Rect(76-preview/2,239-ph/2,preview,ph),surface,3);
                Fill(new Rect(76-preview*fit.x/2,239-ph*fit.y/2,preview*fit.x,ph*fit.y),accent,2);
                Text(133,211,95,"Исходный",ink,12,true);
                Text(133,233,95,"кадр",ink,12,true);
                Hint("Обзор сохранён по обеим осям");
                break;
            case 8:
                motion.Value=Bar(56,"Анимации",motion.Value,0,2);
                Swatch(114,"Акцент",menuTint);
                if(Button(15,159,106,"Мята")) menuTint.Value=mint;
                if(Button(127,159,106,"Лёд")) menuTint.Value=new Color(.43f,.76f,1);
                if(Button(15,199,106,"Сирень")) menuTint.Value=new Color(.78f,.66f,1);
                if(Button(127,199,106,"Закат")) menuTint.Value=new Color(1,.66f,.43f);
                if(Button(15,244,218,"HUD забега")) { drag=0; modal=6; }
                Hint("F8  /  Right Shift");
                break;
        }
        GUI.EndGroup();
    }

    bool Link(float x,float y,float w,string label,bool selected=false)
    {
        var rect=new Rect(x,y,w,30);
        bool hot=rect.Contains(Event.current.mousePosition);
        Text(x,y,w,label,selected?accent:hot?ink:muted,13,true,selected);

        return GUI.Button(rect,GUIContent.none,GUIStyle.none);
    }

    void Hint(string str) { Text(15,287,218,str,muted,12); }
    void Draw(int windowId)
    {
        card=20;
        Fill(new Rect(0,0,panel.width,panel.height),Color.Lerp(surface,accent,.33f),16);
        Fill(new Rect(1,1,panel.width-2,panel.height-2),back,15);
        bool enabledBefore=GUI.enabled;
        GUI.enabled=enabledBefore && modal<0;
        // A short equalizer mark shares the selected theme.
        for(int i=0;i<4;i++)
        {
            int height=i==0?9:i==1?21:i==2?16:11;
            Fill(new Rect(19+5*i,30-height*.5f,3,height),accent,2);
        }
        Text(46,16,134,"World Customizer",ink,14,false,true);
        Fill(new Rect(186,12,298,36),tile,11);
        for(int i=0;i<groups.Length;i++)
        {
            bool selected=group==i && query=="";
            float tab=Tween(-500-i,selected);
            if(tab>0) Fill(new Rect(189+i*73,15,73,30),Color.Lerp(tile,accent,.17f*tab),8);
            if(Link(189+i*73,16,73,groups[i],selected))
            { group=i; page=0; query=""; tabAt=Time.realtimeSinceStartup; GUI.FocusControl(null); }
        }
        Fill(new Rect(500,14,132,32),tile,9);
        Fill(new Rect(512,23,11,11),muted,6);
        Fill(new Rect(514,25,7,7),tile,4);
        Fill(new Rect(522,33,3,3),muted,1);
        GUI.SetNextControlName("search");
        string input=InputBox(new Rect(531,16,94,28),query,36);
        if(input!=query) { query=input; page=0; tabAt=Time.realtimeSinceStartup; }
        if(query=="" && GUI.GetNameOfFocusedControl()!="search") Text(531,16,94,"Поиск",muted,13);
        Text(645,16,44,"Мод",muted,13,true);
        active.Value=Toggle(695,20,active.Value);
        Fill(new Rect(750,14,34,32),tile,9);
        if(Link(748,15,38,"×")) { Dismiss(); Close(); }
        int count=0;
        foreach(int id in layout)
            if(query!="" && (names[id].IndexOf(query,System.StringComparison.OrdinalIgnoreCase)>=0 ||
                keywords[id].IndexOf(query,System.StringComparison.OrdinalIgnoreCase)>=0))
                matches[count++]=id;
        if(query=="")
        {
            for(int i=0;i<3;i++) matches[i]=layout[group*3+i];
            count=3;
        }
        for(int i=0;i<3 && page*3+i<count;i++) Card(matches[page*3+i],i);
        card=21;
        if(count==0) Text(152,210,500,"Ничего не найдено",muted,15,true);
        Fill(new Rect(18,397,768,1),surface);
        if(Button(18,403,99,"Пресеты")) { modal=0; notice=""; }
        if(count>3)
        {
            if(Link(123,405,32,"<")) page=(page+((count-1)/3))%((count+2)/3);
            Text(155,405,52,(page+1)+" / "+((count+2)/3),ink,13,true);
            if(Link(207,405,32,">")) page=(page+1)%((count+2)/3);
        }
        if(Button(count>3?252:125,403,108,sampling?"Замер…":"Замер FPS")) modal=5;
        if(!missingDust && count<=3) Text(264,405,270,"0.16   /   "+regionLabel,muted,12,true);
        if(missingDust && particles.Value) Text(365,405,196,"Частицы недоступны",muted,12);
        if(Link(568,405,100,"Сбросить")) modal=3;
        if(Button(688,403,98,"Готово",true)) { Dismiss(); Close(); }
        GUI.enabled=enabledBefore;
        if(modal>=0)
        {
            card=22;
            Fill(new Rect(0,0,panel.width,panel.height),new Color(0,0,0,.62f),15);
            int h=modal<=1 || modal==6 || modal==5 || modal==4?416:214;
            Rect box=new Rect((panel.width-464)/2,(panel.height-h)/2,464,h);
            Fill(box,tile,17);
            GUI.BeginGroup(new Rect(box.x+24,box.y+24,416,h-40));
            if(modal==0) Presets();
            else if(modal==5) FramePanel();
            else if(modal==6) HudPanel();
            else if(modal==1) Picker();
            else if(modal==4) StylePanel();
            else if(modal==2)
            {
                Text(0,0,350,names[bindIndex],ink,20,false,true);
                Text(0,58,415,"Нажми клавишу, чтобы назначить переключение.",ink);
                Text(0,98,415,"Backspace — убрать привязку. Esc — отменить.",muted,13);
            }
            else
            {
                Text(0,0,350,"Сбросить общие настройки?",ink,19,false,true);
                Text(0,53,415,"Слоты и палитры зон сохранятся.",muted);
                if(Button(0,110,188,"Сбросить",true))
                { foreach(var setting in options) setting.BoxedValue=setting.DefaultValue; Dismiss(); }
            }
            if(Button(374,0,42,"×")) Dismiss();
            GUI.EndGroup();
            if(Event.current.type==EventType.MouseDown && !box.Contains(Event.current.mousePosition)) { Dismiss(); Event.current.Use(); }
        }
        else GUI.DragWindow(new Rect(0,0,184,58));
    }
}
