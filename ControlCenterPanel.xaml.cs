using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace AIQuotaMonitor;

public partial class ControlCenterPanel : System.Windows.Controls.UserControl
{
    private sealed record Row(string Name, string Status, string Evidence);
    internal const string AtlasPage = "https://chatgpt.com/space/page_9711e8b347888191a15e3556d75a4ce6";

    public ControlCenterPanel() => InitializeComponent();

    internal void Present(AtlasRegistry? atlas, HermesOverview? hermes, bool? hermesReachable, MediaState media)
    {
        var now = DateTimeOffset.UtcNow;
        var atlasAge = atlas is null ? "instantané inconnu" :
            (now - atlas.ObservedAt > ControlCenterStorage.AtlasLifetime ? "obsolète · " : "instantané · ") + ShowTime(atlas.ObservedAt);
        var hermesAge = hermes is null ? "aucune donnée" :
            (now - hermes.ObservedAt > ControlCenterStorage.HermesLifetime ? "cache obsolète · " : "relevé · ") + ShowTime(hermes.ObservedAt);
        var hermesSource = hermesReachable switch { true => "joignable", false => "indisponible", _ => "état inconnu" };
        SourceText.Text = $"Atlas · {atlasAge}     |     Hermès · {hermesSource} · {hermesAge}";

        var mediaRow = new Row("PRISM Media", Join(media.Version, media.Label),
            media.ObservedAt is { } mediaAt ? "/api/health · " + ShowTime(mediaAt) : "Première lecture en cours");
        var totalMissions = hermes is null ? 0 : hermes.Missions.Count(m => m.State == "completed");
        var hermesRow = new Row("Hermès Control", hermesSource + (hermes is null ? "" : " · " + HermesMode(hermes)),
            hermes is null ? hermesAge : $"{hermes.Agents.Length} agents · {totalMissions} missions terminées");
        var atlasRow = new Row("Atlas", "Quota individuel et activité live inconnus",
            atlas?.ActivityProofAt is { } proof ? "Test GitHub ponctuel · " + ShowTime(proof) : "Aucune preuve horodatée chargée");

        var today = new List<Row>();
        var projects = new List<Row> { mediaRow };
        if (atlas is { } registry)
        {
            today.AddRange(registry.Projects.Where(p => p.Next?.StartsWith("P1", StringComparison.Ordinal) == true
                    || p.Next?.StartsWith("P0", StringComparison.Ordinal) == true).Take(4)
                .Select(p => new Row(p.Name, p.Status, p.Next)));
            var mediaProject = registry.Projects.FirstOrDefault(p => p.Name.StartsWith("PRISM Media", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(media.Version) && mediaProject is not null)
                projects[0] = mediaRow with { Evidence = Join(mediaRow.Evidence, "Registre Atlas · " + mediaProject.Status) };
            projects.AddRange(registry.Projects.Where(p => !ReferenceEquals(p, mediaProject))
                .Select(p => new Row(p.Name, Join(p.Group, p.Status), Join(p.Evidence, p.Next))));
        }
        else
        {
            projects.Add(new Row("Registre Atlas", "Instantané inconnu", "Le moniteur reste utilisable avec les sources locales."));
        }
        today.AddRange([mediaRow, hermesRow]);
        var agents = new List<Row> { hermesRow, atlasRow };
        if (hermes is { } snapshot)
        {
            agents.AddRange(snapshot.Missions.Select(m => new Row(m.Name, StateLabel(m.State), ResultLabel(m))));
            agents.AddRange(snapshot.Agents.Select(a => new Row(a.Name, StateLabel(a.State), ResultLabel(a))));
        }
        UpdateRows(TodayRows, today);
        UpdateRows(ProjectRows, projects);
        UpdateRows(AgentRows, agents);
    }

    private static void UpdateRows(System.Windows.Controls.ItemsControl view, List<Row> rows)
    {
        if (view.ItemsSource is not IEnumerable<Row> previous || !previous.SequenceEqual(rows)) view.ItemsSource = rows;
    }

    private static string ShowTime(DateTimeOffset value) => value.ToLocalTime().ToString("dd/MM HH:mm");
    private static string Join(params string?[] values) => string.Join(" · ", values.Where(s => !string.IsNullOrWhiteSpace(s)));
    private static string HermesMode(HermesOverview value) => !value.Connected ? "Runs indisponible" :
        value.PolicyMode == "read-only" ? "Runs en lecture seule" : "Runs joignable";
    private static string ResultLabel(HermesEntry entry) => entry.HasResult ? "Résultat enregistré" : "";
    private static string StateLabel(string value) => value switch
    {
        "running" or "submitting" => "En cours",
        "queued" => "En attente",
        "awaiting-human" => "Validation attendue",
        "completed" => "Terminé",
        "failed" => "Échec",
        "interrupted" or "cancelled" => "Interrompu",
        "created" => "Définition créée",
        _ => "État inconnu"
    };

    private void OpenAtlas(object sender, RoutedEventArgs e) => AppLinks.Open(AtlasPage);
}
