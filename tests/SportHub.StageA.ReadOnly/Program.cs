using SportHub.StageA.ReadOnly;

if(args.Length==3&&args[0]=="--review-captured"&&args[1]=="--evidence")return StageACapturedReview.Run(args[2]);
return await StageAExecutor.RunAsync(args);
