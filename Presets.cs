using System.Globalization;
using UnityEngine;

public sealed partial class WorldCustomizer
{
    const string CodePrefix="WK10:";
    string Snapshot()
    {
        string[] fields=new string[options.Length];
        for(int i=0;i<fields.Length;i++) fields[i]=options[i].GetSerializedValue();
        return string.Join("|",fields);
    }

    // Earlier builds inserted fields after the first 30 options and appended extras.
    // Keep only the options still supported, including the three menu settings.
    static string[] Migrate(string[] fields)
    {
        switch(fields.Length)
        {
            case 21: case 30: case 33: return fields;
            case 37: case 39: System.Array.Resize(ref fields,30); break;
            case 42: case 45:
                System.Array.Copy(fields,39,fields,30,3);
                goto case 36;
            case 36: case 40: System.Array.Resize(ref fields,33); break;
            default: return null;
        }
        return fields;
    }

    bool ApplyPreset(string data,bool legacy)
    {
        if(string.IsNullOrEmpty(data) || data.Length>2048+CodePrefix.Length) return false;
        bool wk9=data.StartsWith("WK9:",System.StringComparison.Ordinal);
        bool wk8=data.StartsWith("WK8:",System.StringComparison.Ordinal);
        bool wk7=data.StartsWith("WK7:",System.StringComparison.Ordinal);
        bool wk6=data.StartsWith("WK6:",System.StringComparison.Ordinal);
        bool wk5=data.StartsWith("WK5:",System.StringComparison.Ordinal);
        bool wk4=data.StartsWith("WK4:",System.StringComparison.Ordinal);
        bool wk3=data.StartsWith("WK3:",System.StringComparison.Ordinal);
        bool wk2=data.StartsWith("WK2:",System.StringComparison.Ordinal);
        bool current=data.StartsWith(CodePrefix,System.StringComparison.Ordinal);
        if(wk2 || wk3 || wk4 || wk5 || wk6 || wk7 || wk8 || wk9 || current || data.StartsWith("WK1:",System.StringComparison.Ordinal))
            data=data.Substring(current?CodePrefix.Length:4);
        else if(!legacy) return false;
        string[] values=data.Split('|');
        // WK7 ended with a speed in degrees per second, never use it as an angle.
        if(wk7)
        {
            if(values.Length!=61) return false;
            System.Array.Resize(ref values,60);
        }
        else if(current || wk4 || wk5 || wk6 || wk8 || wk9)
        {
            if(values.Length!=(wk4?45:wk5?54:wk6?60:wk8?63:wk9?78:options.Length)) return false;
        }
        else
        {
            if(wk2 || wk3) { if(values.Length!=(wk2?40:52)) return false; }
            else values=Migrate(values);
            if(values==null) return false;
            // Keep the first 17 fields, particle geometry, hand art, menu and region.
            int count=Mathf.Min(values.Length,33)-21;
            var kept=new string[17+count+(wk2 || wk3?1:0)];
            System.Array.Copy(values,kept,17);
            System.Array.Copy(values,21,kept,17,count);
            if(wk2 || wk3) kept[29]=values[39];
            values=kept;
        }
        var parsed=new object[values.Length];
        for(int i=0;i<values.Length;i++)
        {
            var setting=options[i];
            string s=values[i];
            if(setting.SettingType==typeof(bool))
            {
                bool v;
                if(!bool.TryParse(s,out v)) return false;
                parsed[i]=v;
            }
            else if(setting.SettingType==typeof(Color))
            {
                Color v;
                if(s.Length!=8 || !ColorUtility.TryParseHtmlString("#"+s,out v)) return false;
                parsed[i]=v;
            }
            else if(setting.SettingType==typeof(float))
            {
                float v;
                if(!float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out v) ||
                    float.IsNaN(v) || float.IsInfinity(v)) return false;
                parsed[i]=v;
            }
            else if(setting.SettingType==typeof(int))
            {
                int v;
                if(!int.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out v)) return false;
                parsed[i]=v;
            }
            else return false;
            var range=setting.Description.AcceptableValues;
            if(range!=null && !range.IsValid(parsed[i])) return false;
        }
        for(int i=0;i<parsed.Length;i++) options[i].BoxedValue=parsed[i];
        picking=null;
        return true;
    }

    void Presets()
    {
        Text(0,0,410,"Пресеты",ink,20);
        for(int i=0;i<slots.Length;i++)
        {
            int y=50+60*i;
            Text(0,y,169,"0"+(i+1)+(slots[i].Value==""?"    Пусто":"    Сохранён"),muted);
            if(Button(168,y,115,"Записать"))
            {
                slots[i].Value=CodePrefix+Snapshot();
                Config.Save();
                notice="Сохранено в слот "+(i+1);
            }
            if(Button(292,y,124,"Загрузить",slots[i].Value!=""))
                notice=ApplyPreset(slots[i].Value,true)?"Применён слот "+(i+1):"Слот пуст или несовместим";
        }
        Text(0,232,415,"Обмен текущими настройками",ink);
        if(Button(0,273,201,"Скопировать код"))
        {
            GUIUtility.systemCopyBuffer=CodePrefix+Snapshot();
            notice="Код скопирован";
        }
        if(Button(214,273,202,"Вставить код"))
        {
            string code=GUIUtility.systemCopyBuffer;
            bool valid=code!=null && code.Length<=2048+CodePrefix.Length &&
                (code.StartsWith(CodePrefix,System.StringComparison.Ordinal) || code.StartsWith("WK9:",System.StringComparison.Ordinal) || code.StartsWith("WK8:",System.StringComparison.Ordinal) || code.StartsWith("WK7:",System.StringComparison.Ordinal) || code.StartsWith("WK6:",System.StringComparison.Ordinal) || code.StartsWith("WK5:",System.StringComparison.Ordinal) || code.StartsWith("WK4:",System.StringComparison.Ordinal) || code.StartsWith("WK3:",System.StringComparison.Ordinal) || code.StartsWith("WK2:",System.StringComparison.Ordinal) || code.StartsWith("WK1:",System.StringComparison.Ordinal)) &&
                ApplyPreset(code,false);
            notice=valid?"Настройки применены. Слоты не изменены.":"Некорректный код";
        }
        Text(0,321,420,notice,muted,13);
    }
}
