using QuickDock.Core.Models;
using QuickDock.Core.Storage;

namespace QuickDock.Tests;

/// <summary>Qué pasa cuando lo importado ya existe.</summary>
public sealed class ImportTests : DbTest
{
    private SnippetRepository Sn => new(_db);
    private AutomationRepository Au => new(_db);
    private TemplateRepository Te => new(_db);
    private static string File(Snippet[]? s = null, Automation[]? a = null, Template[]? t = null) =>
        System.Text.Json.JsonSerializer.Serialize(new ExportPackage { Snippets = s?.ToList(), Automations = a?.ToList(), Templates = t?.ToList() }, Json.Options);
    private ImportPlan Plan(string json) => ImportExport.Plan(json, Sn, Au, Te);
    private ImportResult Run(string json, ImportAction act)
    {
        var p = Plan(json); foreach (var c in p.Conflicts) c.Action = act;
        return ImportExport.Apply(p, Sn, Au, Te);
    }
    private static Automation Auto(string name, string trigger, params string[] texts) => new() { Name = name, Trigger = trigger, Steps = [.. texts.Select(x => new AutomationStep { Type = "text", Params = { ["text"] = x } })] };

    [Fact]
    public void PlanFindsRepeatedByNameOrTriggerAndWritesNothing()
    {
        Sn.Save(new() { Name = "Correo", Trigger = "a:", Content = "1" }); Sn.Save(new() { Name = "Firma", Trigger = "f:", Content = "1" });
        var p = Plan(File([new() { Name = "correo", Trigger = "b:", Content = "2" }, new() { Name = "Otra", Trigger = "F:", Content = "2" }, new() { Name = "Nuevo", Trigger = "n:", Content = "2" }]));
        Assert.Equal([("correo", "Correo", true), ("Otra", "Firma", false)], p.Conflicts.Select(c => (c.Name, c.ExistingName, c.ByName)));
        Assert.All(p.Conflicts, c => Assert.Equal(ImportAction.Skip, c.Action));
        Assert.Equal(2, Sn.All().Count);
    }

    [Fact]
    public void IdenticalItemsAreNotAskedAbout()
    {
        var id = Sn.Save(new() { Name = "Correo", Trigger = "a:", Content = "1" }); Au.Save(Auto("A", "x:", "uno")); Te.Save(new() { Name = "T", Content = "t" });
        var json = ImportExport.Export(Sn, Au, null, false, Te); Sn.RecordUse(id);
        Assert.Empty(Plan(json).Conflicts); Assert.Equal(3, Run(json, ImportAction.Skip).Skipped);
    }

    [Fact]
    public void SameNameTwiceInFileIsLossless()
    {
        var json = File([new() { Name = "Correo", Trigger = "a:", Content = "1" }, new() { Name = "Correo", Trigger = "b:", Content = "2" }]);
        Assert.Equal(2, Run(json, ImportAction.Skip).Snippets); Assert.Empty(Plan(json).Conflicts);
    }

    [Fact]
    public void ReplaceKeepsIdentityUsesAndFavorite()
    {
        var id = Sn.Save(new() { Name = "Correo", Trigger = "a:", Content = "1" }); Sn.RecordUse(id); new FavoriteRepository(_db).Set(FavoriteKinds.Snippet, id.ToString(), true);
        var r = Run(File([new() { Name = "Correo", Trigger = "b:", Content = "2", Description = "d" }]), ImportAction.Replace);
        var s = Sn.All().Single(); Assert.Equal((id, "b:", "2", "d", 1), (s.Id, s.Trigger, s.Content, s.Description, s.UseCount));
        Assert.True(new FavoriteRepository(_db).Is(FavoriteKinds.Snippet, id.ToString())); Assert.Equal((0, 1), (r.Snippets, r.Replaced));
    }

    [Fact]
    public void ReplaceNeverStealsATrigger()
    {
        Sn.Save(new() { Name = "Correo", Trigger = "a:", Content = "1" }); Sn.Save(new() { Name = "Firma", Trigger = "f:", Content = "1" });
        Run(File([new() { Name = "Correo", Trigger = "f:", Content = "2" }]), ImportAction.Replace);
        Assert.Equal([("Correo", "a:", "2"), ("Firma", "f:", "1")], Sn.All().Select(s => (s.Name, s.Trigger, s.Content)));
    }

    [Fact]
    public void CombineJoinsContentOnceAndFillsGaps()
    {
        Sn.Save(new() { Name = "Correo", Content = "hola", Category = "Mía" });
        var json = File([new() { Name = "Correo", Trigger = "c:", Hotkey = "Ctrl+Alt+J", Content = "adiós", Description = "d", Category = "Suya" }]);
        for (var i = 0; i < 2; i++) Run(json, ImportAction.Combine);
        var s = Sn.All().Single(); Assert.Equal(("hola\nadiós", "c:", "Ctrl+Alt+J", "d", "Mía"), (s.Content, s.Trigger, s.Hotkey, s.Description, s.Category));
    }

    [Fact]
    public void CombineKeepsLiteralBracesLiteral()
    {
        Sn.Save(new() { Name = "Código", Content = "{fecha}" });
        Run(File([new() { Name = "Código", Content = "if (a) { }", Literal = true }]), ImportAction.Combine);
        var s = Sn.All().Single(); Assert.False(s.Literal); Assert.Equal("{fecha}\nif (a) {{ }}", s.Content);
    }

    [Fact]
    public void ImagesCannotBeCombined()
    {
        Sn.Save(new() { Name = "Logo", Content = "texto" }); var json = File([new() { Name = "Logo", Image = [1, 2] }]);
        Assert.False(Plan(json).Conflicts.Single().CanCombine); Run(json, ImportAction.Combine);
        Assert.Equal(("texto", null), (Sn.All().Single().Content, Sn.All().Single().Image));
    }

    [Fact]
    public void CombineTemplatesJoinsTags()
    {
        Te.Save(new() { Name = "T", Content = "uno", Tags = "a, b" }); Run(File(t: [new() { Name = "T", Content = "dos", Tags = "B, c" }]), ImportAction.Combine);
        Assert.Equal(("uno\ndos", "a, b, c"), (Te.All().Single().Content, Te.All().Single().Tags));
    }

    [Theory]
    [InlineData(ImportAction.Replace, "dos")]
    [InlineData(ImportAction.Combine, "uno,dos")]
    public void ChangedAutomationsEndUpDisabled(ImportAction act, string steps)
    {
        Au.Save(Auto("A", "x:", "uno")); var json = File(a: [Auto("A", "x:", "dos")]);
        for (var i = 0; i < 2; i++) Run(json, act);
        var a = Au.All().Single(); Assert.False(a.Enabled); Assert.Equal(steps, string.Join(",", a.Steps.Select(s => s.Get("text"))));
    }

    [Fact]
    public void KeepBothRenamesAndDropsTakenKeys()
    {
        Sn.Save(new() { Name = "Correo", Trigger = "a:", Hotkey = "Ctrl+Alt+J", Content = "1" });
        for (var i = 2; i < 4; i++) Assert.Equal(1, Run(File([new() { Name = "Correo", Trigger = "a:", Hotkey = "Ctrl+Alt+J", Content = "c" + i }]), ImportAction.KeepBoth).WithoutTrigger);
        Assert.Equal([("Correo", "a:", "Ctrl+Alt+J"), ("Correo (2)", "", ""), ("Correo (3)", "", "")], Sn.All().Select(s => (s.Name, s.Trigger, s.Hotkey)));
    }

    [Fact]
    public void TriggerOfAnotherKindIsNotDuplicated()
    {
        Au.Save(Auto("A", "x:", "uno")); var r = Run(File([new() { Name = "S", Trigger = "X:", Content = "1" }]), ImportAction.Skip);
        Assert.Equal((1, 1, ""), (r.Snippets, r.WithoutTrigger, Sn.All().Single().Trigger));
    }

    [Fact]
    public void ItemDeletedMeanwhileComesInAsNew()
    {
        var id = Sn.Save(new() { Name = "Correo", Content = "1" }); var p = Plan(File([new() { Name = "Correo", Content = "2" }])); p.Conflicts[0].Action = ImportAction.Combine; Sn.Delete(id);
        Assert.Equal(1, ImportExport.Apply(p, Sn, Au, Te).Snippets); Assert.Equal("2", Sn.All().Single().Content);
    }

    [Fact]
    public void FailureLeavesEverythingAsItWas()
    {
        Sn.Save(new() { Name = "Correo", Content = "1" }); _db.Exec("CREATE TRIGGER falla BEFORE INSERT ON automations BEGIN SELECT RAISE(ABORT,'no'); END");
        Assert.ThrowsAny<Exception>(() => Run(File([new() { Name = "Correo", Content = "2" }], [Auto("A", "", "uno")]), ImportAction.Replace));
        Assert.Equal("1", Sn.All().Single().Content);
    }
}
