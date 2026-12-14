using System;
using System.IO;
using System.IO.Packaging;
using System.Text;

namespace DeskGrid {
// Generate a minimal editable Open XML package. No Office installation,
// third-party templates, macros or paths to the user's files are embedded.
static class BlankOffice {
    const string Rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    const string Type="application/vnd.openxmlformats-officedocument.";
    const string Drawing="http://schemas.openxmlformats.org/drawingml/2006/main";
    const string Slides="http://schemas.openxmlformats.org/presentationml/2006/main";
    const string Sheets="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Word="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    const string Names=" xmlns:p='"+Slides+"' xmlns:a='"+Drawing+"' xmlns:r='"+RelNoSlash+"'";
    const string RelNoSlash="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static PackagePart Part(Package pkg,string name,string type,string xml){
        var part=pkg.CreatePart(new Uri(name,UriKind.Relative),Type+type+"+xml",CompressionOption.Normal);
        using(var stream=part.GetStream(FileMode.Create,FileAccess.Write))
        using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write(xml);
        return part;
    }
    static void Link(PackagePart parent,PackagePart child,string type,int index=1){
        parent.CreateRelationship(PackUriHelper.GetRelativeUri(parent.Uri,child.Uri),TargetMode.Internal,Rel+type,"rId"+index);
    }
    internal static byte[] Build(string ext){
        if(ext==".txt"||ext==".md"||ext==".csv")return new byte[0];
        using(var stream=new MemoryStream()){
            using(var pkg=Package.Open(stream,FileMode.Create,FileAccess.ReadWrite)){
                PackagePart main;
                switch(ext){
                    case ".docx":
                        main=Part(pkg,"/word/document.xml","wordprocessingml.document.main",
                          "<w:document xmlns:w='"+Word+"'><w:body><w:p/><w:sectPr><w:pgSz w:w='11906' w:h='16838'/>"+
                          "<w:pgMar w:top='1440' w:right='1440' w:bottom='1440' w:left='1440' w:header='720' w:footer='720' w:gutter='0'/></w:sectPr></w:body></w:document>");
                        break;
                    case ".xlsx":
                        main=Part(pkg,"/xl/workbook.xml","spreadsheetml.sheet.main",
                          "<workbook xmlns='"+Sheets+"' xmlns:r='"+RelNoSlash+"'><sheets><sheet name='Sheet1' sheetId='1' r:id='rId1'/></sheets></workbook>");
                        Link(main,Part(pkg,"/xl/worksheets/sheet1.xml","spreadsheetml.worksheet",
                          "<worksheet xmlns='"+Sheets+"'><sheetData/></worksheet>"),"worksheet");
                        break;
                    case ".pptx":main=Presentation(pkg);break;
                    default:throw new ArgumentException("不支持的文档类型。");
                }
                pkg.CreateRelationship(new Uri(main.Uri.OriginalString.TrimStart('/'),UriKind.Relative),TargetMode.Internal,Rel+"officeDocument","rId1");
            }
            return stream.ToArray();
        }
    }
    const string Shapes="<p:spTree><p:nvGrpSpPr><p:cNvPr id='1' name=''/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"+
        "<p:grpSpPr><a:xfrm><a:off x='0' y='0'/><a:ext cx='0' cy='0'/><a:chOff x='0' y='0'/><a:chExt cx='0' cy='0'/></a:xfrm></p:grpSpPr></p:spTree>";
    const string Inherit="<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>";
    static PackagePart Presentation(Package pkg){
        var main=Part(pkg,"/ppt/presentation.xml","presentationml.presentation.main","<p:presentation"+Names+">"+
            "<p:sldMasterIdLst><p:sldMasterId id='2147483648' r:id='rId1'/></p:sldMasterIdLst>"+
            "<p:sldIdLst><p:sldId id='256' r:id='rId2'/></p:sldIdLst>"+
            "<p:sldSz cx='12192000' cy='6858000'/><p:notesSz cx='6858000' cy='9144000'/></p:presentation>");
        var master=Part(pkg,"/ppt/slideMasters/slideMaster1.xml","presentationml.slideMaster","<p:sldMaster"+Names+">"+
            "<p:cSld><p:bg><p:bgPr><a:solidFill><a:schemeClr val='bg1'/></a:solidFill><a:effectLst/></p:bgPr></p:bg>"+Shapes+"</p:cSld>"+
            "<p:clrMap bg1='lt1' tx1='dk1' bg2='lt2' tx2='dk2' accent1='accent1' accent2='accent2' accent3='accent3' accent4='accent4' accent5='accent5' accent6='accent6' hlink='hlink' folHlink='folHlink'/>"+
            "<p:sldLayoutIdLst><p:sldLayoutId id='2147483649' r:id='rId1'/></p:sldLayoutIdLst></p:sldMaster>");
        var layout=Part(pkg,"/ppt/slideLayouts/slideLayout1.xml","presentationml.slideLayout","<p:sldLayout"+Names+
            " type='blank' preserve='1'><p:cSld name='空白'>"+Shapes+"</p:cSld>"+Inherit+"</p:sldLayout>");
        var slide=Part(pkg,"/ppt/slides/slide1.xml","presentationml.slide","<p:sld"+Names+"><p:cSld>"+Shapes+"</p:cSld>"+Inherit+"</p:sld>");
        var theme=Part(pkg,"/ppt/theme/theme1.xml","theme",Theme());
        Link(main,master,"slideMaster");Link(main,slide,"slide",2);Link(main,theme,"theme",3);
        Link(master,layout,"slideLayout");Link(master,theme,"theme",2);
        Link(layout,master,"slideMaster");Link(slide,layout,"slideLayout");
        return main;
    }
    static string Theme(){
        string[] keys={"dk1","lt1","dk2","lt2","accent1","accent2","accent3","accent4","accent5","accent6","hlink","folHlink"};
        string[] colors={"000000","FFFFFF","1B2540","EEF2FF","4455DA","198774","E78533","567BBF","9D539C","6F8094","145BB5","804EA6"};
        var xml=new StringBuilder("<a:theme xmlns:a='"+Drawing+"' name='简洁'><a:themeElements><a:clrScheme name='简洁'>");
        for(int i=0;i<keys.Length;i++)xml.Append("<a:"+keys[i]+"><a:srgbClr val='"+colors[i]+"'/></a:"+keys[i]+">");
        const string font="<a:latin typeface='Calibri'/><a:ea typeface='微软雅黑'/><a:cs typeface='Arial'/>";
        const string fill="<a:solidFill><a:schemeClr val='phClr'/></a:solidFill>";
        const string effect="<a:effectStyle><a:effectLst/></a:effectStyle>";
        xml.Append("</a:clrScheme><a:fontScheme name='简洁'><a:majorFont>"+font+"</a:majorFont><a:minorFont>"+font+"</a:minorFont></a:fontScheme>");
        xml.Append("<a:fmtScheme name='简洁'><a:fillStyleLst>"+fill+fill+fill+"</a:fillStyleLst><a:lnStyleLst>");
        for(int i=1;i<=3;i++)xml.Append("<a:ln w='"+(12700*i)+"'>"+fill+"<a:prstDash val='solid'/></a:ln>");
        return xml.Append("</a:lnStyleLst><a:effectStyleLst>"+effect+effect+effect+"</a:effectStyleLst>"+
            "<a:bgFillStyleLst>"+fill+fill+fill+"</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>").ToString();
    }
}
}
