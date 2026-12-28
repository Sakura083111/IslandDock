using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Markup;
using System.Windows.Shell;
using System.Web.Script.Serialization;

sealed partial class Finder {
    [DllImport("IslandGlass.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int FinderChange(IntPtr owner,int command,
        [MarshalAs(UnmanagedType.LPArray,ArraySubType=UnmanagedType.LPWStr,SizeParamIndex=3)]string[] sources,int count,string destination,string name);
    bool operating;
    internal static bool Busy{get{return instance!=null&&instance.operating;}}
    void Error(string text){MessageBox.Show(this,text,"访达",MessageBoxButton.OK,MessageBoxImage.Information);}
    string[] Selected(){return files.SelectedItems.Cast<Entry>().Select(f=>f.PathName).ToArray();}
    Entry At(object origin){
        var d=origin as DependencyObject;if(d==null)return null;
        var item=ItemsControl.ContainerFromElement(files,d) as ListBoxItem;
        return item==null?null:item.Content as Entry;
    }
    void OpenItem(){
        var f=files.SelectedItem as Entry;if(f==null)return;
        if(f.Folder)Navigate(f.PathName);else Shell.Open(f.PathName);
    }
    static bool GoodName(string name){
        if(String.IsNullOrWhiteSpace(name)||name.EndsWith(".")||name!=name.Trim()||name.Length>255||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
        return !System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    void NameItem(bool create){
        var f=files.SelectedItem as Entry;
        if(!create&&(f==null||files.SelectedItems.Count!=1))return;
        var stack=new StackPanel{Margin=new Thickness(19)};
        var value=new TextBox{Text=create?"新建文件夹":f.Name,FontSize=15,Padding=new Thickness(6),Margin=new Thickness(0,3,0,12)};
        stack.Children.Add(value);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};stack.Children.Add(buttons);
        var w=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Title=create?"新建文件夹":"重命名",
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Content=stack,Width=410,SizeToContent=SizeToContent.Height};
        var yes=new Button{Content=create?"创建":"确定",IsDefault=true,Width=76,Height=30};
        buttons.Children.Add(new Button{Content="取消",IsCancel=true,Width=76,Height=30,Margin=new Thickness(0,0,9,0)});buttons.Children.Add(yes);
        yes.Click+=delegate{
            if(!GoodName(value.Text)){MessageBox.Show(w,"请输入有效的文件名。");return;}
            string path=Path.Combine(current.folder,value.Text);
            if((File.Exists(path)||Directory.Exists(path))&&(create||!Same(path,f.PathName))){MessageBox.Show(w,"此名称已被使用，请换一个名称。");return;}
            w.DialogResult=true;
        };
        w.Loaded+=delegate{value.Focus();value.Select(0,create||f.Folder?value.Text.Length:Path.GetFileNameWithoutExtension(value.Text).Length);};
        if(w.ShowDialog()==true)Change(create?4:3,create?new string[0]:new[]{f.PathName},current.folder,value.Text);
    }
    bool Change(int cmd,string[] sources,string dest,string name=null){
        if(operating||sources==null||cmd!=4&&sources.Length==0)return false;
        if((cmd==3||cmd==4)&&!GoodName(name))return false;
        if(sources.Any(p=>!ValidPath(p)||Directory.GetParent(p)==null)){Error("请选取本机磁盘上的文件或文件夹。");return false;}
        if(cmd==0||cmd==1){
            if(!ValidPath(dest)||!Directory.Exists(dest))return false;
            foreach(string source in sources){
                if(Directory.Exists(source)&&(dest.TrimEnd('\\')+"\\").StartsWith(source.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)){
                    Error("不能把文件夹放进它自己或它的子文件夹。");return false;
                }
            }
        }
        if(cmd==2&&MessageBox.Show(this,"将选中的 "+sources.Length+" 个项目移到回收站？\n若系统提示无法回收，请取消以免永久删除。","访达",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return false;
        operating=true;StopWatch();
        try{
            int hr=FinderChange(hwnd,cmd,sources,sources.Length,dest,name);
            if(hr<0&&hr!=unchecked((int)0x800704c7))Marshal.ThrowExceptionForHR(hr);
            return hr==0;
        }catch(Exception ex){Error("操作未完成。\n"+ex.Message);return false;}
        finally{operating=false;Load(false);}
    }
    void Copy(bool cut){
        var paths=Selected();if(paths.Length==0)return;
        try{
            var data=new DataObject();data.SetData(DataFormats.FileDrop,paths);
            data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(cut?2:1)));
            Clipboard.SetDataObject(data,true);
            info.Text=(cut?"已剪切 ":"已复制 ")+paths.Length+" 项";
        }catch(Exception e){Error(e.Message);}
    }
    void Paste(){
        try{
            if(!Clipboard.ContainsFileDropList())return;
            var paths=Clipboard.GetFileDropList().Cast<string>().ToArray();
            var stream=Clipboard.GetData("Preferred DropEffect") as MemoryStream;
            bool move=stream!=null&&stream.Length>=4&&BitConverter.ToInt32(stream.ToArray(),0)==2;
            if(move&&MessageBox.Show(this,"将 "+paths.Length+" 项移动到 "+current.folder+"？","访达",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
            Change(move?1:0,paths,current.folder);
        }catch(Exception e){Error(e.Message);}
    }
    void SetupDrag(){
        reload.Tick+=delegate{reload.Stop();if(!operating)Load(false);};
        Point start=new Point();Entry pressed=null;
        files.PreviewMouseLeftButtonDown+=(s,e)=>{pressed=At(e.OriginalSource);start=e.GetPosition(files);};
        files.MouseMove+=(s,e)=>{
            if(pressed==null||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(files)-start).Length<7)return;
            pressed=null;var paths=Selected();if(paths.Length==0)return;
            try{DragDrop.DoDragDrop(files,new DataObject(DataFormats.FileDrop,paths),DragDropEffects.Copy);}catch(Exception ex){Error(ex.Message);}
        };
        files.AllowDrop=true;
        files.PreviewDragOver+=(s,e)=>{e.Handled=true;e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;};
        files.PreviewDrop+=(s,e)=>{
            e.Handled=true;
            try{
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths==null||paths.Any(p=>!ValidPath(p)))return;
                var f=At(e.OriginalSource);var dest=f!=null&&f.Folder?f.PathName:current.folder;
                if(paths.All(p=>Same(Path.GetDirectoryName(p)??"",dest)))return;
                Change(0,paths,dest);
            }catch(Exception ex){Error(ex.Message);}
        };
    }
    static void Choice(ContextMenu menu,string title,Action click){
        var item=new MenuItem{Header=title};item.Click+=delegate{click();};menu.Items.Add(item);
    }
    void Menu(FrameworkElement target){
        var menu=new ContextMenu{PlacementTarget=target};var f=files.SelectedItem as Entry;
        if(f!=null){
            Choice(menu,"打开",OpenItem);Choice(menu,"快速查看     Space",QuickLook);
            if(f.Folder)Choice(menu,"在新标签页打开",()=>NewPage(f.PathName));
            menu.Items.Add(new Separator());
            Choice(menu,"复制     Ctrl+C",()=>Copy(false));Choice(menu,"剪切     Ctrl+X",()=>Copy(true));
            if(files.SelectedItems.Count==1)Choice(menu,"重命名     F2",()=>NameItem(false));
            Choice(menu,"移到回收站…",()=>Change(2,Selected(),null));
            menu.Items.Add(new Separator());
        }
        Choice(menu,"粘贴     Ctrl+V",Paste);Choice(menu,"新建文件夹…",()=>NameItem(true));
        Choice(menu,"新建标签页     Ctrl+T",()=>NewPage(current.folder));
        Choice(menu,hidden?"隐藏隐形文件":"显示隐形文件",()=>{hidden=!hidden;Load(false);});
        Choice(menu,"在资源管理器中打开",()=>Shell.Open(current.folder));
        menu.IsOpen=true;
    }
    void Keys(object sender,KeyEventArgs e){
        bool ctrl=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(ctrl&&key==Key.L){address.Focus();address.SelectAll();}
        else if(ctrl&&key==Key.F){find.Focus();find.SelectAll();}
        else if(ctrl&&key==Key.T)NewPage(current.folder);
        else if(ctrl&&key==Key.W)ClosePage(current);
        else if(ctrl&&key==Key.Tab)SelectPage(pages[(pages.IndexOf(current)+1)%pages.Count]);
        else if(ctrl&&key==Key.D1)View(true);
        else if(ctrl&&key==Key.D2)View(false);
        else if(ctrl&&key==Key.N&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0)NameItem(true);
        else if(key==Key.F5)Load(false);
        else if(key==Key.Escape&&find.IsKeyboardFocused){find.Clear();files.Focus();}
        else if(Keyboard.Modifiers==ModifierKeys.Alt&&key==Key.Left)Travel(false);
        else if(Keyboard.Modifiers==ModifierKeys.Alt&&key==Key.Right)Travel(true);
        else if(Keyboard.Modifiers==ModifierKeys.Alt&&key==Key.Up)ParentFolder();
        else if(Keyboard.FocusedElement is TextBox)return;
        else if(ctrl&&key==Key.V)Paste();
        else if(!files.IsKeyboardFocusWithin)return;
        else if(ctrl&&key==Key.C)Copy(false);
        else if(ctrl&&key==Key.X)Copy(true);
        else if(ctrl&&key==Key.A)files.SelectAll();
        else if(key==Key.Delete)Change(2,Selected(),null);
        else if(key==Key.F2)NameItem(false);
        else if(key==Key.Enter)OpenItem();
        else if(key==Key.Back)Travel(false);
        else if(key==Key.Space)QuickLook();
        else return;
        e.Handled=true;
    }
}