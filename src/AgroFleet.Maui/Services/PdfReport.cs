using AgroFleet.Application;
using SkiaSharp;

namespace AgroFleet.Maui.Services;

internal static class PdfReport
{
    internal static void Save(string path,FleetReport report,string organization,DateOnly first,DateOnly last,DateOnly today)
    {
        const float width=842, height=595, margin=29, leading=13;
        float cellWidth=(width-2*margin)/report.Columns.Length;
        using var sans=SKFontManager.Default.MatchCharacter('Ж') ?? SKTypeface.FromFamilyName("sans-serif");
        using var caption=new SKFont(sans,16);
        using var font=new SKFont(sans,10);
        using var ink=new SKPaint { Color=SKColor.Parse("#152C22"), IsAntialias=true };
        using var rule=new SKPaint { Color=SKColor.Parse("#C3D0C6"), StrokeWidth=0.55f };
        using var shade=new SKPaint { Color=SKColor.Parse("#E8F0E9") };
        using var document=SKDocument.CreatePdf(path);
        if (document is null) throw new IOException("Не удалось создать PDF.");
        SKCanvas canvas=null!;
        float y=0;
        int page=0;

        string[][] Lines(IEnumerable<string> cells) => cells.Select(x => Wrap(x,font,cellWidth-12)).ToArray();
        void Row(string[][] data,float rowHeight,bool header)
        {
            if (header) canvas.DrawRect(margin,y,width-2*margin,rowHeight,shade);
            for (int col=0;col<data.Length;col++)
            {
                float x=margin+col*cellWidth;
                canvas.DrawLine(x,y,x,y+rowHeight,rule);
                for (int line=0;line<data[col].Length;line++)
                    canvas.DrawText(data[col][line],x+6,y+14+line*leading,SKTextAlign.Left,font,ink);
            }
            canvas.DrawLine(width-margin,y,width-margin,y+rowHeight,rule);
            y+=rowHeight;
            canvas.DrawLine(margin,y,width-margin,y,rule);
        }

        void Begin()
        {
            canvas=document.BeginPage(width,height);
            page++;
            canvas.DrawText(organization,margin,38,SKTextAlign.Left,font,ink);
            canvas.DrawText(report.Name,margin,64,SKTextAlign.Left,caption,ink);
            canvas.DrawText($"Период {first:dd.MM.yyyy} — {last:dd.MM.yyyy}       Сформировано {today:dd.MM.yyyy}       Строк {report.Rows.Length}",
                margin,86,SKTextAlign.Left,font,ink);
            canvas.DrawText($"AgroFleet    {page}",width-margin,height-20,SKTextAlign.Right,font,ink);
            y=100;
            var headers=Lines(report.Columns);
            Row(headers,headers.Max(x=>x.Length)*leading+8,true);
        }

        Begin();
        foreach (var values in report.Rows)
        {
            var cells=Lines(values.Select(x=>x switch { DateOnly day=>day.ToString("dd.MM.yyyy"), null=>"—", _=>x.ToString()??"" }));
            int lineCount=cells.Max(x=>x.Length);
            for (int offset=0;offset<lineCount;)
            {
                int available=(int)((height-y-49)/leading);
                if (available==0) { document.EndPage(); Begin(); continue; }
                int count=Math.Min(available,lineCount-offset);
                Row(cells.Select(x=>x.Skip(offset).Take(count).ToArray()).ToArray(),count*leading+8,false);
                offset+=count;
            }
        }
        if (report.Rows.Length==0) canvas.DrawText("За период записей нет.",margin,y+19,SKTextAlign.Left,font,ink);
        document.EndPage();
        document.Close();
    }

    private static string[] Wrap(string text,SKFont font,float width)
    {
        var lines=new List<string>();
        foreach (var paragraph in text.Replace("\r","").Split('\n'))
        {
            string left=paragraph.Trim();
            while (font.MeasureText(left)>width)
            {
                int count=1;
                while (count<left.Length && font.MeasureText(left[..(count+1)])<=width) count++;
                int blank=left.LastIndexOf(' ',count-1,count);
                if (blank>0) count=blank;
                if (char.IsHighSurrogate(left[count-1]) && count<left.Length) count++;
                lines.Add(left[..count].TrimEnd());
                left=left[count..].TrimStart();
            }
            lines.Add(left);
        }
        return lines.ToArray();
    }
}
