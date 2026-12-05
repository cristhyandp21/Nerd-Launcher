using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static partial class Vanilla
{
    internal static bool Supports(string id)
    {
        Version version;
        return id != null && Regex.IsMatch(id, @"\A[1-9][0-9]?\.[0-9]{1,2}(\.[0-9]{1,2})?\z") &&
            Version.TryParse(id, out version) && version >= new Version(1, 12, 2);
    }

    private static readonly string[] IncludedReleases = (
        "26.2 26.1 1.21.11 1.21.10 1.21.9 1.21.8 1.21.7 1.21.6 1.21.5 1.21.4 1.21.3 1.21.2 1.21.1 1.21 " +
        "1.20.6 1.20.5 1.20.4 1.20.3 1.20.2 1.20.1 1.20 1.19.4 1.19.3 1.19.2 1.19.1 1.19 " +
        "1.18.2 1.18.1 1.18 1.17.1 1.17 1.16.5 1.16.4 1.16.3 1.16.2 1.16.1 1.16 " +
        "1.15.2 1.15.1 1.15 1.14.4 1.14.3 1.14.2 1.14.1 1.14 1.13.2 1.13.1 1.13 1.12.2").Split(' ');

    internal static string[] AvailableReleases(string root)
    {
        try { return Releases(root, false); }
        catch (Exception) { return (string[])IncludedReleases.Clone(); }
    }

    internal static string[] Releases(string root, bool update)
    {
        var path = Path.Combine(root, "release-catalog.json");
        byte[] bytes;
        if (update) bytes = Fetch(Manifest, MojangMeta, 8 * 1024 * 1024);
        else if (File.Exists(path) && new FileInfo(path).Length <= 8 * 1024 * 1024) bytes = File.ReadAllBytes(path);
        else return (string[])IncludedReleases.Clone();
        var versions = ((object[])Json(bytes)["versions"]).Select(Object)
            .Where(item => Field(item, "type") == "release").Select(item => Field(item, "id"))
            .Where(Supports).Distinct().ToArray();
        if (versions.Length == 0) throw new InvalidDataException("O catálogo não contém versões compatíveis.");
        if (update)
        {
            Directory.CreateDirectory(root);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                File.WriteAllBytes(temp, bytes);
                Commit(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        return versions;
    }
}

internal sealed partial class Dashboard
{
    private ComboBox VersionPicker(Popup dialog, FlowLayoutPanel owner, string selected)
    {
        var picker = new StyledComboBox { Width = 520, DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Surface, ForeColor = Ink, FlatStyle = FlatStyle.Flat,
            IntegralHeight = false, DropDownHeight = 248, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 23 };
        picker.DrawItem += (sender, e) =>
        {
            if (e.Index < 0) return;
            bool selectedRow = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selectedRow ? Purple : Surface)) e.Graphics.FillRectangle(fill, e.Bounds);
            var box = e.Bounds; box.X += 6;
            TextRenderer.DrawText(e.Graphics, (string)picker.Items[e.Index], picker.Font, box, Ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        };
        picker.Items.AddRange(Vanilla.AvailableReleases(root).Concat(new[] { selected }).Distinct().ToArray());
        picker.SelectedItem = selected;
        Field(owner, "Versão do Minecraft Vanilla", picker);
        var refresh = Btn("Atualizar catálogo da Mojang", null); refresh.Width = 270;
        refresh.Click += async (sender, e) =>
        {
            refresh.Enabled = false;
            refresh.Text = "Consultando…";
            try
            {
                var versions = await Task.Run(() => Vanilla.Releases(root, true));
                if (dialog.IsDisposed) return;
                var selection = (string)picker.SelectedItem;
                picker.Items.Clear();
                picker.Items.AddRange(versions.Concat(new[] { selection }).Distinct().ToArray());
                picker.SelectedItem = selection;
                refresh.Text = "Catálogo atualizado";
            }
            catch (Exception ex) { if (!dialog.IsDisposed) { refresh.Text = "Tentar atualizar novamente"; PopupMessage(dialog, ErrorText(ex)); } }
            finally { if (!dialog.IsDisposed) refresh.Enabled = true; }
        };
        owner.Controls.Add(refresh);
        return picker;
    }
}
