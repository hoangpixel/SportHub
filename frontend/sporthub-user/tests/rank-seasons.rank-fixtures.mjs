// Browser-only DTO fixtures. Not imported by application code and never writes to a database.
export const visualRanks = [
  ['CHALLENGER',950], ['GRANDMASTER',850], ['MASTER',750], ['DIAMOND',650], ['EMERALD',550],
  ['PLATINUM',450], ['GOLD',350], ['SILVER',250], ['BRONZE',150], ['IRON',50],
];
export const visualStanding = ([rankTier,ratingPoints],index) => ({
  userId:index+1,position:index+1,rankTier,ratingPoints,rankedMatches:12,wins:8,losses:3,draws:1,
});
export async function installRankFixtures(page,origin) {
  const api=origin+'/__fixture/api';
  const season={id:9,sportId:3,sportName:'Cầu lông',seasonNumber:11,name:'SportHub · Mùa thi đấu',status:'ACTIVE',startAt:'2026-11-01T00:00:00Z',endAt:'2026-12-01T00:00:00Z'};
  await page.route(api+'/season-rankings/sports/3/current*',r=>r.fulfill({json:{season,dataStatus:'CURRENT',sort:'RatingPoints DESC, UserId ASC',total:11,page:1,size:20,items:[...visualRanks.map(visualStanding),visualStanding(['FUTURE_TIER',37],10)]}}));
  const entries=visualRanks.map((rank,index)=>{
    if(index===0)return {season,dataStatus:'CURRENT',current:visualStanding(rank,0),final:null};
    const startAt=new Date(Date.UTC(2026,10-index,1)).toISOString();
    const endAt=new Date(Date.UTC(2026,11-index,1)).toISOString();
    return {
      season:{...season,id:100+index,seasonNumber:11-index,name:`Mùa lịch sử ${11-index}`,status:'CLOSED',startAt,endAt,closedAt:endAt},
      dataStatus:'FINAL',current:null,final:{...visualStanding(rank,index),userId:1,position:61,nextSeasonInitialRating:Math.floor(rank[1]/2)},
    };
  });
  await page.route(api+'/season-rankings/me*',r=>r.fulfill({json:{total:entries.length,page:1,size:10,items:entries}}));
}
