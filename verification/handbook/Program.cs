using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Newtonsoft.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Reflection;

void Check(bool ok,string message){if(!ok)throw new Exception(message);}
var root=Path.GetFullPath(args[0]);
var dir=Path.Combine(root,"assets","homesteadglow");
var guidePath=Path.Combine(dir,"config","handbook","homesteadglow-guide.json");
// Use the actual game's own page class and its normal JSON schema.
var page=JsonConvert.DeserializeObject<GuiHandbookTextPage>(File.ReadAllText(guidePath))!;
Check(page.PageCode=="homesteadglow-guide"&&page.CategoryCode=="guide","Native guide category or ID incorrect");
Check(page.Title=="homesteadglow:handbook-guide-title" && page.Text=="homesteadglow:handbook-guide-text","Localization keys not bound");
var itemCodes=Directory.GetFiles(Path.Combine(dir,"itemtypes"),"*.json").Select(p=>System.Text.Json.JsonDocument.Parse(File.ReadAllText(p)).RootElement.GetProperty("code").GetString()!).ToHashSet();
Check(itemCodes.Count==7,"Expected seven items");
var recipes=Directory.GetFiles(Path.Combine(dir,"recipes","grid"),"*.json").Select(p=>System.Text.Json.JsonDocument.Parse(File.ReadAllText(p))).ToArray();
Check(recipes.Length==7,"Expected seven recipes");
foreach(var code in itemCodes){
    var r=recipes.Single(p=>p.RootElement.GetProperty("output").GetProperty("code").GetString()=="homesteadglow:"+code).RootElement;
    Check(r.GetProperty("output").GetProperty("quantity").GetInt32()==16,"Incorrect yield");
    var pattern=r.GetProperty("ingredientPattern").GetString()!;
    Check(pattern.Count(c=>c=='F')==2&&pattern.Count(c=>c=='R')==1&&pattern.Count(c=>c=='G')==1,"Incorrect ingredients");
}
foreach(var lang in new[]{"en","de"}){
    var keys=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Path.Combine(dir,"lang",lang+".json")))!;
    Check(keys["handbook-guide-title"].Contains("HomesteadGlow"),"Missing title");
    var text=keys["handbook-guide-text"];
    var links=Regex.Matches(text,"<a href=\"handbook://([^\"]+)\">([^<]+)</a>");
    Check(links.Count==7,"Expected seven links");
    foreach(var code in itemCodes){
        var stack=new ItemStack(new Item{Code=new AssetLocation("homesteadglow:"+code)});
        // Ask the game's handbook itself for the exact link target for an unmodified item stack.
        var expected=GuiHandbookItemStackPage.PageCodeForStack(stack);
        Check(links.Cast<Match>().Count(x=>x.Groups[1].Value==expected&&x.Groups[2].Value==keys["item-"+code])==1,"Incorrect link or localized name for "+code);
    }
    var logger=DispatchProxy.Create<ILogger,StrictLogger>();
    var tokens=VtmlParser.Tokenize(logger,text);
    Check(tokens.Length>0,"Empty native VTML token list");
    IEnumerable<VtmlTagToken> Tags(IEnumerable<VtmlToken> source){
        foreach(var token in source)if(token is VtmlTagToken t){yield return t;if(t.ChildElements!=null)foreach(var child in Tags(t.ChildElements))yield return child;}
    }
    var parsedLinks=Tags(tokens).Where(t=>t.Name=="a").ToArray();
    Check(parsedLinks.Length==7,"Native VTML did not create seven links");
    foreach(var link in links.Cast<Match>())
        Check(parsedLinks.Count(t=>t.Attributes.TryGetValue("href",out var href)&&href=="handbook://"+link.Groups[1].Value)==1,"Native VTML corrupted a handbook href");

    Console.WriteLine($"PASS {lang}: native guide category, qualified localization keys, seven exact native handbook page codes, matching localized item names, recipes and quantities; native VTML parsed all seven hyperlinks.");
}

public class StrictLogger : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod,object?[]? args)
    {
        if(targetMethod?.Name is "Error" or "Warning" or "Fatal")throw new Exception("Native VTML parser logged: "+string.Join(" ",args??[]));
        return targetMethod?.ReturnType==typeof(void)?null:targetMethod?.ReturnType.IsValueType==true?Activator.CreateInstance(targetMethod.ReturnType):null;
    }
}
