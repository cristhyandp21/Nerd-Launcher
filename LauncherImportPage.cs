using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Dashboard
{
    private void ImportFromOtherLaunchers()
    {
        if (busy || signingIn) return;
        var fields = Column();
        using (var dialog = Dialog("Importar de outro launcher", fields))
        {
            dialog.ClientSize = new Size(720, 640);
            fields.Controls.Add(LabelText("Selecione a pasta de instâncias do CurseForge ou do Modrinth App. Os arquivos de origem só serão copiados.", 11, Muted, false, 660));
            fields.Controls.Add(LabelText("CurseForge: " + LauncherImport.DefaultCurseForgeHint(), 9, Muted, false, 660));
            fields.Controls.Add(LabelText("Modrinth App: " + LauncherImport.DefaultModrinthHint(), 9, Muted, false, 660));

            var pathBox = Input(520, 200);
            pathBox.ReadOnly = true;
            pathBox.AccessibleName = "Pasta de origem";
            var browse = Btn("Escolher pasta…", null);
            fields.Controls.Add(Row(pathBox, browse));

            var status = LabelText("Nenhuma pasta selecionada.", 11, Muted, false, 660);
            fields.Controls.Add(status);

            var list = new CheckedListBox
            {
                Width = 660,
                Height = 280,
                BackColor = Surface,
                ForeColor = Ink,
                BorderStyle = BorderStyle.FixedSingle,
                CheckOnClick = true,
                IntegralHeight = false,
                AccessibleName = "Instâncias detectadas"
            };
            fields.Controls.Add(list);

            var detail = LabelText("A importação cria uma nova instância isolada no Nerd Launcher. Loaders não suportados ficam desmarcados.", 10, Muted, false, 660);
            fields.Controls.Add(detail);

            var detected = new List<LauncherImport.ExternalInstance>();
            bool confirmed = false;

            Action refreshChecks = () =>
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var item = detected[i];
                    if (!item.Supported)
                    {
                        list.SetItemChecked(i, false);
                        // CheckedListBox não desabilita item a item; reforçamos no clique.
                    }
                }
            };

            list.ItemCheck += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= detected.Count) return;
                if (!detected[e.Index].Supported && e.NewValue == CheckState.Checked)
                    e.NewValue = CheckState.Unchecked;
            };

            list.SelectedIndexChanged += (s, e) =>
            {
                int i = list.SelectedIndex;
                if (i < 0 || i >= detected.Count) { detail.Text = ""; return; }
                var item = detected[i];
                detail.Text = item.Supported
                    ? item.Summary + "\nOrigem: " + item.SourcePath
                    : item.Summary + "\n" + item.UnsupportedReason + "\nOrigem: " + item.SourcePath;
            };

            Action<string> loadFolder = folder =>
            {
                pathBox.Text = folder ?? "";
                list.Items.Clear();
                detected.Clear();
                detail.Text = "";
                if (string.IsNullOrEmpty(folder))
                {
                    status.Text = "Nenhuma pasta selecionada.";
                    return;
                }
                try
                {
                    var items = LauncherImport.Discover(folder);
                    detected.AddRange(items);
                    foreach (var item in items)
                    {
                        int index = list.Items.Add(item.Summary);
                        if (item.Supported) list.SetItemChecked(index, true);
                    }
                    int ok = items.Count(i => i.Supported);
                    int bad = items.Length - ok;
                    status.Text = items.Length == 0
                        ? "Nenhuma instância CurseForge/Modrinth detectada nesta pasta."
                        : items.Length + " detectada(s): " + ok + " importável(is)" + (bad > 0 ? ", " + bad + " incompatível(is)." : ".");
                    refreshChecks();
                }
                catch (Exception ex)
                {
                    status.Text = ErrorText(ex);
                }
            };

            browse.Click += (s, e) =>
            {
                using (var picker = new FolderBrowserDialog
                {
                    Description = "Pasta de instâncias do CurseForge ou Modrinth App",
                    ShowNewFolderButton = false
                })
                {
                    string hint = LauncherImport.DefaultCurseForgeHint();
                    if (Directory.Exists(hint)) picker.SelectedPath = hint;
                    else
                    {
                        string mr = LauncherImport.DefaultModrinthHint();
                        if (Directory.Exists(mr)) picker.SelectedPath = mr;
                    }
                    if (picker.ShowDialog(dialog) == DialogResult.OK) loadFolder(picker.SelectedPath);
                }
            };

            var import = Btn("Importar selecionadas", () =>
            {
                if (list.CheckedItems.Count == 0)
                {
                    PopupMessage(dialog, "Marque ao menos uma instância compatível para importar.");
                    return;
                }
                confirmed = true;
                dialog.DialogResult = DialogResult.OK;
            }, true);
            var worlds = Btn("Importar só mundos…", () =>
            {
                dialog.DialogResult = DialogResult.Ignore;
            });
            var cancel = Btn("Cancelar", () => dialog.DialogResult = DialogResult.Cancel);
            fields.Controls.Add(Row(import, worlds, cancel));
            dialog.CancelButton = cancel;

            var result = dialog.ShowDialog(this);
            if (result == DialogResult.Ignore)
            {
                ImportWorldsOnly();
                return;
            }
            if (result != DialogResult.OK || !confirmed) return;

            var selected = new List<LauncherImport.ExternalInstance>();
            for (int i = 0; i < list.Items.Count; i++)
                if (list.GetItemChecked(i) && detected[i].Supported) selected.Add(detected[i]);
            if (selected.Count == 0) return;
            RunInstanceImport(selected);
        }
    }

    private void ImportWorldsOnly()
    {
        if (busy || signingIn) return;
        if (data.Instances.Count == 0)
        {
            PopupMessage(this, "Crie ou importe uma instância antes de adicionar mundos avulsos.");
            return;
        }
        var fields = Column();
        using (var dialog = Dialog("Importar mundos", fields))
        {
            dialog.ClientSize = new Size(620, 360);
            fields.Controls.Add(LabelText("Copia pastas de mundo (level.dat) para a pasta saves de uma instância existente. A origem não é alterada.", 11, Muted, false, 560));
            var instances = new StyledComboBox { Width = 520, BackColor = Surface, ForeColor = Ink, AccessibleName = "Instância de destino" };
            foreach (var item in data.Instances)
                instances.Items.Add(item.Name + " · MC " + item.GameVersion);
            instances.SelectedIndex = 0;
            Field(fields, "Instância de destino", instances);
            var pathBox = Input(400, 200);
            pathBox.ReadOnly = true;
            var browse = Btn("Pasta de mundos…", null);
            fields.Controls.Add(Row(pathBox, browse));
            string selectedFolder = null;
            browse.Click += (s, e) =>
            {
                using (var picker = new FolderBrowserDialog
                {
                    Description = "Pasta saves, pasta de um mundo ou instância com saves",
                    ShowNewFolderButton = false
                })
                {
                    if (picker.ShowDialog(dialog) == DialogResult.OK)
                    {
                        selectedFolder = picker.SelectedPath;
                        pathBox.Text = selectedFolder;
                    }
                }
            };
            bool ok = false;
            var confirm = Btn("Copiar mundos", () =>
            {
                if (string.IsNullOrEmpty(selectedFolder) || instances.SelectedIndex < 0)
                {
                    PopupMessage(dialog, "Escolha a instância de destino e a pasta de mundos.");
                    return;
                }
                ok = true;
                dialog.DialogResult = DialogResult.OK;
            }, true);
            var cancel = Btn("Cancelar", () => dialog.DialogResult = DialogResult.Cancel);
            fields.Controls.Add(Row(confirm, cancel));
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) != DialogResult.OK || !ok) return;
            var target = data.Instances[instances.SelectedIndex];
            RunWorldImport(selectedFolder, target);
        }
    }

    private async void RunInstanceImport(List<LauncherImport.ExternalInstance> selected)
    {
        if (busy || signingIn || selected == null || selected.Count == 0) return;
        string summary = selected.Count == 1
            ? "Importar \"" + selected[0].Name + "\"? A origem não será movida nem alterada."
            : "Importar " + selected.Count + " instâncias? Cada uma vira um perfil novo e isolado. A origem não será alterada.";
        if (PopupMessage(this, summary, "Confirmar importação", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var operation = new CancellationTokenSource();
        busy = canCancel = true;
        preparation = operation;
        activity = "Importando instâncias…";
        BeginHomeTransfer("Importação");
        Go("Downloads");
        IProgress<string> progress = new Progress<string>(value =>
        {
            if (preparation == operation && !operation.IsCancellationRequested)
            {
                activity = value;
                UpdateActivityView();
            }
        });
        var created = new List<Instance>();
        try
        {
            int memory = Preferences.MemoryValid(data.Memory) ? data.Memory : 4096;
            for (int i = 0; i < selected.Count; i++)
            {
                operation.Token.ThrowIfCancellationRequested();
                var source = selected[i];
                progress.Report("Importando " + (i + 1) + "/" + selected.Count + ": " + source.Name);
                var profile = await Task.Run(() => LauncherImport.ImportInstance(root, source, memory, progress.Report, operation.Token));
                if (!testing && !InstanceServers.Seed(root, Path.Combine(root, "instances", profile.GameVersion, profile.Id)))
                { /* endereços oficiais ficam em Servidores */ }
                data.Instances.Insert(0, profile);
                created.Add(profile);
                try { PersistTrayPreferences(); }
                catch
                {
                    data.Instances.Remove(profile);
                    created.Remove(profile);
                    throw;
                }
            }
            activity = created.Count == 1
                ? "Instância importada. Use Instalar na página Instâncias para baixar Minecraft/loader."
                : created.Count + " instâncias importadas. Use Instalar em cada perfil para baixar Minecraft/loader.";
        }
        catch (Exception ex)
        {
            activity = operation.IsCancellationRequested ? "Importação cancelada." : ErrorText(ex);
        }
        finally
        {
            busy = canCancel = false;
            preparation = null;
            operation.Dispose();
            Go("Downloads");
            EndHomeTransfer(true);
        }
    }

    private async void RunWorldImport(string sourceFolder, Instance target)
    {
        if (busy || signingIn || target == null || !data.Instances.Contains(target)) return;
        if (PopupMessage(this, "Copiar mundos para \"" + target.Name + "\"? Pastas com o mesmo nome recebem sufixo. A origem não será alterada.",
            "Confirmar mundos", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var operation = new CancellationTokenSource();
        busy = canCancel = true;
        preparation = operation;
        activity = "Importando mundos…";
        BeginHomeTransfer(target.Name);
        Go("Downloads");
        IProgress<string> progress = new Progress<string>(value =>
        {
            if (preparation == operation && !operation.IsCancellationRequested)
            {
                activity = value;
                UpdateActivityView();
            }
        });
        try
        {
            string game = Path.Combine(root, "instances", target.GameVersion, target.Id);
            await Task.Run(() => LauncherImport.ImportWorlds(sourceFolder, game, progress.Report, operation.Token));
            activity = "Mundos copiados para " + target.Name + ".";
        }
        catch (Exception ex)
        {
            activity = operation.IsCancellationRequested ? "Importação de mundos cancelada." : ErrorText(ex);
        }
        finally
        {
            busy = canCancel = false;
            preparation = null;
            operation.Dispose();
            Go("Downloads");
            EndHomeTransfer(true);
        }
    }
}
