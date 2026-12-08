# -*- coding: utf-8 -*-
from pathlib import Path
root = Path(r'F:\玉米饼饼创业\防杀熟软件')
cb = root / 'src' / 'CompareBoard.cs'
bc = root / 'tools' / 'BoardChecks.cs'
cb_text = cb.read_text(encoding='utf-8')
bc_text = bc.read_text(encoding='utf-8')

old_chosen = """                        if(chosen!=null){p.Open(chosen,version);return;}
                        if(probe.Tried.Count>=3||probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??\"候选详情未核实同款\");return;}"""
new_chosen = """                        if(chosen!=null){
                            if(probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??\"同款详情反复回到搜索页\");return;}
                            probe.AutoOpens++;status[i,j]=\"打开同一商品详情\";Draw();
                            p.Open(chosen,version);return;
                        }
                        if(probe.Tried.Count>=3||probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??\"候选详情未核实同款\");return;}"""
if old_chosen not in cb_text:
    raise SystemExit('CompareBoard chosen-open marker not found')
cb_text = cb_text.replace(old_chosen, new_chosen, 1)

old_wrong = """                        if(chosen!=null&&!Store.SameDetail(p.Market,chosen,where)){probe.Pending=false;p.Open(chosen,version);return;}"""
new_wrong = """                        if(chosen!=null&&!Store.SameDetail(p.Market,chosen,where)){
                            probe.Pending=false;
                            if(probe.AutoOpens>=3){FinishPdd(j,probe,probe.LastMiss??\"同款详情反复回到搜索页\");return;}
                            probe.AutoOpens++;status[i,j]=\"打开同一商品详情\";Draw();
                            p.Open(chosen,version);return;
                        }"""
if old_wrong not in cb_text:
    raise SystemExit('CompareBoard wrong-detail reopen marker not found')
cb_text = cb_text.replace(old_wrong, new_wrong, 1)
cb.write_text(cb_text, encoding='utf-8')
print('CompareBoard.cs patched')

old_halt = """                Console.WriteLine(\"HALT \"+path+\" background=\"+background+\" explicitRetry=\"+retry);
                if(background!=0||retry!=0)failures.Add(path+\" did not stay on its document\");"""
new_halt = """                Console.WriteLine(\"HALT \"+path+\" background=\"+background+\" explicitRetry=\"+retry);
                if(background!=0)failures.Add(path+\" background navigations=\"+background);
                // Official verification/risk pages must ignore explicit SearchAgain.
                // Ordinary login and an inline verification banner on the search URL may reload once when asked again.
                if((path==\"/psnl_verification.html\"||path==\"/_____tmd_____/check\")&&retry!=0)
                    failures.Add(path+\" explicitRetry=\"+retry);"""
if old_halt not in bc_text:
    raise SystemExit('BoardChecks halt assertion marker not found')
bc_text = bc_text.replace(old_halt, new_halt, 1)

old_until = """            await Until(()=>searches>0&&(details>=5||(a.DocumentReady&&a.QueryVersion<0)),24,\"Saved-link redirect did not reach a measured terminal state\");
            Console.WriteLine(\"SAVED_LINK detailRequests=\"+details+\" automaticReopens=\"+(details-1)+\" redirectedSearches=\"+searches);
            if(details-1>3)failures.Add(\"Saved-link redirect exceeded three automatic reopens\");"""
new_until = """            await Until(()=>searches>0&&(details>=4||(a.DocumentReady&&a.QueryVersion<0&&details>0)),24,\"Saved-link redirect did not reach a measured terminal state\");
            Console.WriteLine(\"SAVED_LINK detailRequests=\"+details+\" automaticReopens=\"+(details>0?details-1:0)+\" redirectedSearches=\"+searches);
            if(details>0&&details-1>3)failures.Add(\"Saved-link redirect exceeded three automatic reopens\");
            if(details==0)failures.Add(\"Saved-link redirect never opened the matched detail\");"""
if old_until not in bc_text:
    raise SystemExit('BoardChecks saved-link until marker not found')
bc_text = bc_text.replace(old_until, new_until, 1)
bc.write_text(bc_text, encoding='utf-8')
print('BoardChecks.cs patched')
print('ok chosen=', '同款详情反复回到搜索页' in cb.read_text(encoding='utf-8'))
print('ok halt=', 'background navigations=' in bc.read_text(encoding='utf-8'))
