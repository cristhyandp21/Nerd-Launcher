using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    internal void TestStyledSelect()
    {
        var fields=Column();
        using(var dialog=Dialog("Seletores · teste visual",fields)){
            dialog.ClientSize=new Size(600,430);
            var skins=new StyledComboBox{Width=220};
            skins.Items.AddRange(new object[]{"Steve · clássico","Alex · braços finos"});skins.SelectedIndex=0;
            Field(fields,"Modelo de skin",skins);
            var versions=new StyledComboBox{Width=520};
            versions.Items.AddRange(Enumerable.Range(1,140).Select(i=>(object)("Versão "+i)).ToArray());versions.SelectedIndex=0;
            Field(fields,"Versões (lista longa)",versions);
            var disabled=new StyledComboBox{Width=220,Enabled=false};disabled.Items.Add("Indisponível");disabled.SelectedIndex=0;Field(fields,"Desativado",disabled);
            var close=Btn("Fechar",()=>dialog.Close());fields.Controls.Add(close);dialog.CancelButton=close;
            Exception failure=null;
            using(var timer=new Timer{Interval=150}){
                timer.Tick+=(s,e)=>{
                    timer.Stop();
                    try{
                        if(popups.Count!=1)throw new InvalidOperationException("Popup de seletores ausente.");
                        int changes=0;skins.SelectedIndexChanged+=(a,b)=>changes++;
                        skins.Focus();
                        var point=new IntPtr((18<<16)|15);
                        InputMessage(skins.Handle,0x0201,new IntPtr(1),point);
                        InputMessage(skins.Handle,0x0202,IntPtr.Zero,point);
                        Application.DoEvents();
                        if(!skins.DroppedDown)throw new InvalidOperationException("Clique não abriu o seletor.");
                        skins.TestChooseRow(1);
                        if(skins.DroppedDown||skins.SelectedIndex!=1||changes!=1)throw new InvalidOperationException("Seleção com mouse incorreta: aberto="+skins.DroppedDown+" índice="+skins.SelectedIndex+" eventos="+changes);
                        skins.TestKey(Keys.Up);
                        if(skins.SelectedIndex!=0||changes!=2)throw new InvalidOperationException("Teclado não alterou a seleção.");
                        for(int n=0;n<12;n++){
                            versions.TestKey(Keys.F4);
                            if(!versions.DroppedDown)throw new InvalidOperationException("Abertura por teclado falhou.");
                            versions.TestListKey(Keys.End);
                            if(n==0)versions.TestSaveList("nerd-select-open-preview.png");
                            versions.TestListKey(Keys.Escape);
                            if(versions.DroppedDown||versions.SelectedIndex!=0)throw new InvalidOperationException("Escape alterou a seleção.");
                        }
                        versions.TestKey(Keys.F4);versions.TestListKey(Keys.End);versions.TestListKey(Keys.Enter);
                        if(versions.SelectedIndex!=139||versions.DroppedDown)throw new InvalidOperationException("Confirmação da última opção falhou.");
                        disabled.DroppedDown=true;if(disabled.DroppedDown)throw new InvalidOperationException("Seletor desativado abriu.");
                        using(var image=new Bitmap(skins.Width,skins.Height)){
                            skins.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                            for(int x=8;x<image.Width-8;x++){
                                var pixel=image.GetPixel(x,1);
                                if(pixel.R>200&&pixel.G>200&&pixel.B>200)throw new InvalidOperationException("Borda branca detectada.");
                            }
                            image.Save("nerd-select-skin-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                        using(var image=new Bitmap(ClientSize.Width,ClientSize.Height)){
                            Controls[0].DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                            image.Save("nerd-select-states-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }catch(Exception ex){failure=ex;}
                    finally{skins.DroppedDown=false;versions.DroppedDown=false;dialog.Close();}
                };
                timer.Start();dialog.ShowDialog(this);
            }
            if(failure!=null)throw failure;
        }
    }
}
