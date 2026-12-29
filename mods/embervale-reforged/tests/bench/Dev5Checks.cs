using System.Globalization;
using EmbervaleReforged;
using Kiln;

internal static class Dev5Checks
{
    private static void Check(bool pass,string why) { if (!pass) throw new Exception(why); }

    internal static void Run(string? output)
    {
        var culture=CultureInfo.InvariantCulture;
        var stock=GemStatistics.Stock[1378756449];
        GemResolution Run(GemEvidence metadata,string? text,GemStatRow[]? rows=null) =>
            GemDescriptionResolver.Resolve(stock.Item,metadata,text,rows??stock.Rows,ItemRarity.Uncommon,culture);
        var missing=new GemEvidence(false,Guid.Empty,false);
        var exact=missing with {HasDefinition=true,Program=stock.Program};
        Check(Run(exact,"<b>Course rapide.</b>").Readout.Description=="Course rapide.","clean localized text first");
        Check(Run(exact,"Increases by %k").RejectedText && Run(exact,"Damage …").Source==GemTextSource.Stock,"reject token and dots");
        Check(Run(missing,null).Identity==GemIdentity.Corroborated &&
            Run(missing with {HasDefinition=true},"...").Source==GemTextSource.Stock,"stats corroborate missing definition or program");
        Check(Run(missing,null,[]).Identity==GemIdentity.NoDefinition &&
            Run(missing with {HasDefinition=true},null,[]).Identity==GemIdentity.NoProgram,"no corroboration means no invented description");
        Check(Run(missing with {IsWeaponGem=true,ItemGuid=stock.ItemGuid},null,[]).Source==GemTextSource.Stock,"known item identity while live stat rows are pending");
        Check(Run(exact,null,[]).Readout.Description!=null,"matching program yields static text before stats");
        Check(Run(exact with {Program=Guid.NewGuid()},null).Identity==GemIdentity.Conflict &&
            Run(exact with {DataProgram=Guid.NewGuid()},null).Identity==GemIdentity.Conflict &&
            Run(missing with {ItemGuid=Guid.NewGuid(),IsWeaponGem=true},null).Source==GemTextSource.None,"known contradictory identifiers");
        Check(Run(missing,null,[stock.Rows[0] with {Format="Float"},stock.Rows[1]]).Identity==GemIdentity.Conflict,"incompatible native row signature");
        Check(Run(exact with {FromMod=true},null).Source==GemTextSource.None &&
            Run(exact with {FromMod=true},"A clone’s own effect.").Source==GemTextSource.Native,"keep valid authored clone text only");
        Check(GemDescriptionResolver.Resolve(42,missing,null,stock.Rows,null,culture) is
            {Identity:GemIdentity.Unknown,Readout:{Description:null,Rows.Length:2}},"unknown retains stats without paragraph");

        var swiftness=Run(missing,null).Readout;
        var current=swiftness.AtLevel(stock.Item,17,.15f);
        var after=swiftness.AtLevel(stock.Item,18,.15f);
        Check(current.Stats.Select(s=>s.Text).SequenceEqual(new[]{"14","5s"}) &&
            after.Stats.Select(s=>s.Text).SequenceEqual(new[]{"15","5s"}) &&
            current.Text!.Contains("14 cutting damage for 5 seconds") && after.Text!.Contains("15 cutting damage for 5 seconds"),"Swiftness current and target match");
        Check(ReferenceEquals(swiftness.AtLevel(stock.Item,17,.15f).Stats,current.Stats) &&
            !swiftness.AtLevel(stock.Item,17,null).Text!.Contains("14"),"cache by level and keep static when base factor is missing");

        var retaliation=GemStatistics.Stock[2157770933];
        var counter=GemDescriptionResolver.Resolve(retaliation.Item,missing,"%k",retaliation.Rows,null,culture).Readout.AtLevel(retaliation.Item,15,.15f);
        Check(counter.Text!.Contains("38% chance") && counter.Text.Contains("38 extra blunt damage") && !counter.Text.Contains("+38"),"Retaliation balanced signs and percent");
        var puncture=GemStatistics.Stock[844759039];
        var punctured=GemDescriptionResolver.Resolve(puncture.Item,missing,null,puncture.Rows.Reverse().ToArray(),null,culture).Readout.AtLevel(puncture.Item,9,.15f);
        Check(punctured.Text!.Contains("3.4 seconds") && punctured.Text.Contains("7 extra piercing"),"Puncturing uses IDs independent of data order");
        var sample=stock.Rows[1] with {Raw=1000};
        var singular=Run(exact,null,[stock.Rows[0],sample]).Readout.AtLevel(stock.Item,17,.15f);
        Check(singular.Text!.Contains("1 second.") && !singular.Text.Contains("1 seconds"),"singular duration");

        var cache=new GemReadoutCache();
        var failed=cache.Get(stock.Item,7,"en-us",0).Refresh!.Value;
        cache.Complete(failed,Run(missing,null,[]),0);
        Check(cache.Get(stock.Item,7,"en-us",150).Refresh==null,"no per-frame lookups");
        var retry=cache.Get(stock.Item,7,"en-us",1600).Refresh!.Value;
        Check(cache.Complete(retry,Run(missing,null),1600) &&
            cache.Get(stock.Item,7,"en-us",1601).Value!.Description!=null,"delayed data replaces empty effect");
        var language=cache.Get(stock.Item,7,"fr-fr",1750).Refresh!.Value;
        var world=cache.Get(stock.Item,8,"fr-fr",1751).Refresh!.Value;
        Check(!cache.Complete(language,Run(exact,"Old world."),1752) &&
            cache.Complete(world,Run(exact,"Nouvel effet."),1752) &&
            cache.Get(stock.Item,8,"fr-fr",1753).Value?.Description=="Nouvel effet.","world, language and stale callback isolation");

        var coverage=new List<string>();
        foreach (var row in GemStatistics.Stock.Values)
        {
            var production=GemDescriptionResolver.Resolve(row.Item,missing,"%k",row.Rows,null,culture);
            var detail=production.Readout.AtLevel(row.Item,17,.15f);
            Check(production.Source==GemTextSource.Stock && detail.Text!=null &&
                detail.Text!=production.Readout.Description && GemStatistics.Clean(detail.Text)==detail.Text,
                $"current-level dynamic fallback for stock gem {row.Item}");
            Check(production.Readout.AtLevel(row.Item,17,null).Text!=null,"static summary remains without scaling");
            coverage.Add($"{row.Item}\t{detail.Text}\t{production.Readout.Description}");
        }
        if (output!=null) File.WriteAllLines(Path.Combine(output,"description-coverage.tsv"),coverage);
        Console.WriteLine("PASS production resolver, partial and conflicting metadata, cache recovery, and dynamic plus static coverage for all 29 stock gems.");
    }
}
