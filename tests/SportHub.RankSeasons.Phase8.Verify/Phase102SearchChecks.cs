using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Services;

namespace SportHub.RankSeasons.Phase8.Verify;

internal static class Phase102SearchChecks
{
    public static async Task Run(Phase8Suite suite)
    {
        var group=await suite.Group("p102_search");
        var first=await suite.Season(group.SeasonId);
        // FixtureCommitJournal records each owned Season before commit; cleanup uses exact registered IDs.
        await using(var c=suite.Context())
        {
            await using var tx=await c.Database.BeginTransactionAsync();
            for(var number=2;number<=26;number++)
            {
                var suffix=number switch{2=>"100%_safe!",3=>"literal_under_score",4=>"quote'",_=>"ordinary"};
                c.RankSeasons.Add(new RankSeason(group.SportId,number,first.Name+"_SearchMùa_"+suffix,
                    first.EndAt.AddDays(number*30),first.EndAt.AddDays(number*30+20),DateTime.UtcNow));
            }
            await c.SaveChangesAsync();await tx.CommitAsync();
        }
        await using(var c=suite.Context())
        {
            var reader=new SeasonRankingReader(c);
            var all=await reader.SeasonsAsync(group.SportId,1,100,default);
            suite.Check(all.Total==26 && all.Items.Select(s=>s.SeasonNumber).SequenceEqual(Enumerable.Range(1,26).Reverse()),"Unfiltered public Season ordering changed.");
            var page1=await reader.SeasonsAsync(group.SportId,1,5,default," SearchMùa ");
            var page2=await reader.SeasonsAsync(group.SportId,2,5,default,"SearchMùa");
            suite.Check(page1.Total==25 && page2.Total==25 && page1.Items.Count==5 && page2.Items.Count==5,"Search pagination/total wrong.");
            suite.Check(page1.Items.Select(s=>s.Id).Intersect(page2.Items.Select(s=>s.Id)).Count()==0 && page2.Items.First().SeasonNumber==21,"Search pages overlap or ordering unstable.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"000025")).Items.Any(s=>s.SeasonNumber==25),"Exact numeric Season search failed.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"100%")).Items.Single().SeasonNumber==2,"Percent search became SQL wildcard.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"100_")).Total==0,"Underscore search became SQL wildcard.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"safe!")).Items.Single().SeasonNumber==2,"Literal exclamation search failed.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"quote'")).Items.Single().SeasonNumber==4,"Literal quote search failed.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,20,default,"' OR 1=1 --")).Total==0,"SQL-like input broadened query.");
            suite.Check((await reader.SeasonsAsync(group.OtherSportId,1,20,default,"SearchMùa")).Total==0,"Search leaked another Sport.");
            suite.Check((await reader.SeasonsAsync(group.SportId,1,100,default," ")).Items.Select(s=>s.Id).SequenceEqual(all.Items.Select(s=>s.Id)),"Blank search is not backward compatible.");
            suite.Check((await reader.SeasonsAsync(group.SportId,9,5,default,"SearchMùa")).Items.Count==0,"Out-of-range page fabricated results.");
            foreach(var (page,size,search) in new[]{(0,20,"ok"),(1,101,"ok"),(1,20,new string('x',151))})
            {
                try{await reader.SeasonsAsync(group.SportId,page,size,default,search);suite.Check(false,"Invalid search request accepted.");}
                catch(ArgumentException){suite.Check(true,"Bounded validation.");}
            }
        }
    }
}
