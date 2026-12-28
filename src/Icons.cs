using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Art{
    public static Color Col(string c){return (Color)ColorConverter.ConvertFromString("#"+c);}
    public static Brush B(string c){return new SolidColorBrush(Col(c));}
    public static Brush G(string a,string b,double deg=90){return new LinearGradientBrush(Col(a),Col(b),deg);}
    static Geometry shape=Geometry.Parse("M32 0 C55 0 64 0 64 32 C64 57 63 64 32 64 C6 64 0 63 0 32 C0 6 2 0 32 0Z");
    static void PathFill(DrawingContext d,Brush b,string s){d.DrawGeometry(b,null,Geometry.Parse(s));}
    static void Circle(DrawingContext d,string c,double x,double y,double r){d.DrawEllipse(B(c),null,new Point(x,y),r,r);}
    static void Line(DrawingContext d,string c,double n,string s){
        var p=new Pen(B(c),n){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        d.DrawGeometry(null,p,Geometry.Parse(s));
    }
    static void Bubble(DrawingContext d,double x,double y,double w,bool flip){
        d.PushTransform(new TranslateTransform(x,y));
        d.PushTransform(new ScaleTransform((flip?-1:1)*w,w));
        PathFill(d,G("FFFFFF","E5FFEF"),"M-12 11 L-13 17 L-6 13 C13 18 25 0 12 -10 C0 -20 -21 -12 -18 2 Q-17 8 -12 11Z");
        Circle(d,"177F49",-6,-3,2);Circle(d,"177F49",6,-3,2);
        d.Pop();d.Pop();
    }
    public static ImageSource Icon(int i,string path=null){
        var v=new DrawingGroup();
        using(var d=v.Open()){
            d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,64,64));
            if(i<9){
                d.PushClip(shape);
                d.DrawGeometry(G("FFFFFF","E9EBF1"),null,shape);
            }
            switch(i){
            case 0:
                d.DrawGeometry(G("6AE2FF","0873F8"),null,shape);
                PathFill(d,G("FCFEFF","CDE7FF"),"M36 -1 Q26 17 27 35 L36 35 Q36 54 42 65 H66 V-1Z");
                Line(d,"182340",2.9,"M16 18 V26 M47 18 V26 M13 40 Q31 55 51 39");
                break;
            case 1:
                d.DrawGeometry(G("505465","202232"),null,shape);
                string[] colors={"FF655B","FFB536","48D76F","55C8FF","5681FF","D478FF","F3568D","FF945B","35DCC7"};
                for(int j=0;j<9;j++){
                    var q=Col(colors[j]);var t=Color.FromRgb((byte)Math.Min(255,q.R+44),(byte)Math.Min(255,q.G+43),(byte)Math.Min(255,q.B+45));
                    d.DrawRoundedRectangle(new LinearGradientBrush(t,q,90),null,new Rect(9+j%3*16,9+j/3*16,14,14),4.5,4.5);
                }break;
            case 2:
                Circle(d,"FFBE0B",32,32,26);
                PathFill(d,G("FF5741","DF3025"),"M9.5 19 A26 26 0 0 1 54.52 19 L32 19 L22 40Z");
                PathFill(d,G("18AF62","128849",45),"M9.5 19 L22 39 L43 38 L31 58 A26 26 0 0 1 9.5 19Z");
                Circle(d,"FFFFFF",32,32,13.3);Circle(d,"2388F7",32,32,10.7);break;
            case 3:
                d.DrawGeometry(G("64EB69","06BA52"),null,shape);
                Bubble(d,26,27,1.02,false);
                d.DrawEllipse(B("24C651"),null,new Point(41,39),16.6,14.1);
                Bubble(d,42,40,.84,true);break;
            case 4:
                // Match the installed player, including custom installations.
                var music=WindowList.MusicIcon(path);
                d.DrawGeometry(G("FFFFFF","F6F7F0"),null,shape);
                d.DrawEllipse(B("19BB9415"),null,new Point(32,33.6),25.6,25.6);
                if(music!=null)d.DrawImage(music,new Rect(6,6,52,52));
                else{
                    Circle(d,"FFDF00",32,32.5,25.2);
                    PathFill(d,G("0BCBC2","0DB95B"),"M39.5 6 Q37 15 31 20 L42 39 C49 52 31 61 24 50 C19 41 27 32 36 35 L23 13 Q22 11 25 11 Q34 10 39.5 6Z");
                }
                break;
            case 5:
                for(int k=0;k<6;k++){d.PushTransform(new RotateTransform(60*k,32,32));Line(d,"16191F",3.5,"M25.25 35.9 V21.6 L34.65 16.2 A12 12 0 0 1 51.74 31.8");d.Pop();}
                break;
            case 6:
                PathFill(d,G("159EF1","0062B8"),"M8 21 L14 16 L45 40 L45 56 L8 25Z");
                PathFill(d,G("006BC2","219CFF"),"M8 39 L45 8 L45 24 L14 48 L8 44Z");
                PathFill(d,G("50C9FF","108FEA"),"M44 8 Q46 7 48 8 L56 12 L56 52 L46 57 L44 56Z");break;
            case 7:
                Line(d,"14151A",5.6,"M53 18 L12 39 V46 H46 V42 M53 46 L12 25 V18 H46 V22");
                break;
            case 8:
                d.DrawGeometry(G("172042","086FA8"),null,shape);
                PathFill(d,B("FFFFFF"),"M-1 28 L22 38 L32 23 L44 32 L28 47 L14 46 L-1 39Z");
                Circle(d,"FFFFFF",42,23,13);Circle(d,"143761",42,23,9);Circle(d,"FFFFFF",42,23,6.8);
                Circle(d,"FFFFFF",21,44,9);Circle(d,"164779",21,44,6.8);
                Line(d,"FFFFFF",7,"M0 33 L21 43");break;
            case 9:
                PathFill(d,G("67DEFF","0986DD"),"M2 14 Q2 9 7 9 H23 Q26 9 30 14 L32 15 H57 Q62 15 62 20 V50 Q62 55 57 55 H7 Q2 55 2 49Z");
                d.DrawRoundedRectangle(B("E0F9FF"),null,new Rect(5,18,54,30),3,3);
                d.DrawRoundedRectangle(G("91E7FF","32A5FB"),new Pen(B("88DDFFFF"),.8),new Rect(1,21,62,35),5,5);
                Line(d,"187DC2",3.3,"M32 28 V48 M23 39 L32 48 L41 39");break;
            case 10:
                var g=new LinearGradientBrush();
                g.StartPoint=new Point(0,0);g.EndPoint=new Point(1,0);
                g.GradientStops.Add(new GradientStop(Col("B2BCCB"),0));g.GradientStops.Add(new GradientStop(Col("FCFDFF"),.28));g.GradientStops.Add(new GradientStop(Col("CFD6E2"),.74));g.GradientStops.Add(new GradientStop(Col("949EAD"),1));
                PathFill(d,g,"M9 10 H55 L50 56 Q48 63 32 63 Q16 63 14 56Z");
                for(int j=-3;j<4;j++)d.DrawLine(new Pen(B("409099AB"),2.5),new Point(32+6*j,20),new Point(32+4.7*j,55));
                d.DrawEllipse(G("8A96A5","DEE3EC"),new Pen(B("FBFEFF"),2.8),new Point(32,10),22,6);break;
            }
            if(i<9){d.DrawGeometry(null,new Pen(G("BFFFFFFF","26000000"),1.3),shape);d.Pop();}
        }
        v.Freeze();return new DrawingImage(v);
    }
}
