using UnityEngine;

// Fixed storage. Sort once, outside normal sampling, after 15 seconds of gameplay.
internal sealed class WCFrameWindow
{
    readonly float[] milliseconds=new float[32768];
    double elapsed;
    int count;
    public double Seconds { get { return elapsed; } }
    public double Fps { get { return count/elapsed; } }
    public double Average { get { return 1000*elapsed/count; } }
    public float P95 { get; private set; }

    public void Reset() { elapsed=0; count=0; P95=0; }

    public bool Add(float seconds)
    {
        if(!(seconds>0) || float.IsInfinity(seconds)) return false;
        milliseconds[count++]=seconds*1000;
        elapsed+=seconds;
        if(elapsed<15 && count<milliseconds.Length) return false;
        System.Array.Sort(milliseconds,0,count);
        P95=milliseconds[(count*95+99)/100-1];
        return true;
    }
}

public sealed partial class WorldCustomizer
{
    WCFrameWindow sample;
    bool sampling,sampleEnabled;
    int settleFrames;
    readonly string[,] frameResults=new string[2,3];
    string sampleNote="";

    void MeasureFrames()
    {
        if(!sampling) return;
        if(active.Value!=sampleEnabled || !playerReady)
        {
            sampling=false;
            sampleNote="Условия изменились. Запустите замер заново.";
            return;
        }
        if(!inRun || open || !Application.isFocused)
        {
            settleFrames=2;
            return;
        }
        if(settleFrames>0) { settleFrames--; return; }
        if(!sample.Add(Time.unscaledDeltaTime)) return;
        sampling=false;
        string result=string.Format("{0:F1} FPS    {1:F2} мс    P95 {2:F2} мс",sample.Fps,sample.Average,sample.P95);
        int row=sampleEnabled?1:0;
        frameResults[row,0]=sample.Fps.ToString("F1");
        frameResults[row,1]=sample.Average.ToString("F2");
        frameResults[row,2]=sample.P95.ToString("F2");
        sampleNote="Замер завершён";
        Logger.LogInfo("Frame sample mod="+sampleEnabled+" "+result+" duration="+sample.Seconds.ToString("F2"));
    }

    void FramePanel()
    {
        Text(0,0,350,"Производительность",ink,18,false,true);
        Text(0,35,416,"15 секунд в забеге. Меню и паузы исключены.",ink,13);
        Text(0,59,416,"Для сравнения повторите маршрут в обоих режимах.",ink,13);
        Text(10,89,102,"Эффекты",ink,13);
        Text(112,89,84,"FPS",ink,13,true);
        Text(196,89,110,"Кадр, мс",ink,13,true);
        Text(306,89,110,"P95, мс",ink,13,true);
        for(int i=0;i<2;i++)
        {
            int y=119+i*36;
            bool measured=frameResults[i,0]!=null;
            Fill(new Rect(0,y-2,416,32),measured?surface:back,6);
            Text(10,y,102,i==1?"Включены":"Выключены",ink,13);
            if(!measured) Text(112,y,304,"Нет замера",ink,13,true);
            else
            {
                Text(112,y,84,frameResults[i,0],Color.white,15,true,true);
                Text(196,y,110,frameResults[i,1],Color.white,15,true,true);
                Text(306,y,110,frameResults[i,2],Color.white,15,true,true);
            }
        }
        Text(0,189,416,"P95 — время, в которое уложились 95% кадров.",ink,13);
        string mode=!ornament.Value || !active.Value || !edgeMaterial?"выключен":gpuOutline?"GPU-шейдер":
            !forceSync && SystemInfo.supportsAsyncGPUReadback?"асинхронный кэш":"кэш масок";
        Text(0,217,416,"Контур рук · "+mode,ink,13);
        string info=sampling?"Собрано "+sample.Seconds.ToString("F1")+" из 15 с. Закройте меню для продолжения.":
            !playerReady?"Начните забег для замера":sampleNote;
        Text(0,250,416,info,ink,13);
        bool prev=GUI.enabled;
        GUI.enabled=prev && (playerReady || sampling);
        if(Button(0,295,416,sampling?"Отменить замер":active.Value?"Замер с эффектами":"Замер без эффектов",!sampling))
        {
            sampleNote="";
            if(sampling) sampling=false;
            else
            {
                if(sample==null) sample=new WCFrameWindow();
                sample.Reset();
                sampleEnabled=active.Value;
                sampling=true;
                settleFrames=2;
                Dismiss(); Close();
            }
        }
        GUI.enabled=prev;
    }
}
