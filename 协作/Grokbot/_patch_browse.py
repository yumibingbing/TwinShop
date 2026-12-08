from pathlib import Path
path = Path("src/CompareBoard.cs")
text = path.read_text(encoding="utf-8")
old1 = (
    "        internal void Changed(ShopPane p){ReadPage(p,null);}\n"
    "        private async void CheckTaoDeadline(int account,int request,Comparison product,int version){"
)
new1 = (
    "        internal void Changed(ShopPane p){ReadPage(p,null);}\n"
    "        private static bool IsActiveQueryStatus(string s){\n"
    "            return s==\"正在查询\"||s==\"等待网页\"||s==\"等待页面加载\"||s==\"已自动选中 · 正在读取详情\"||\n"
    "                s==\"打开同一商品详情\"||s==\"正在核对拼多多商品详情\"||s==\"候选详情待核规格或价格\"||\n"
    "                s==\"搜索页尚无报价\"||s==\"待核候选\";\n"
    "        }\n"
    "        private async void CheckTaoDeadline(int account,int request,Comparison product,int version){"
)
if old1 not in text:
    raise SystemExit("anchor1 missing")
text = text.replace(old1, new1, 1)
old2 = (
    "        private async void ReadPage(ShopPane p,ShopPane.Observation first)\n"
    "        {\n"
    "            if(closing||p==null||p.Market==null||!p.DocumentReady)return;\n"
    "            if(selectingPane==p&&selectingVersion==lookupVersion)return;\n"
    "            if(IsBrowsed(p))RefreshSuggestions();\n"
    "            if(Product==null)return;\n"
    "            int i=p.Market.Index,j=p.Account==\"A\"?0:1,serial=++scans[i,j],version=lookupVersion;var product=Product;ulong document=p.DocumentId;"
)
new2 = (
    "        private async void ReadPage(ShopPane p,ShopPane.Observation first)\n"
    "        {\n"
    "            if(closing||p==null||p.Market==null||!p.DocumentReady)return;\n"
    "            if(selectingPane==p&&selectingVersion==lookupVersion)return;\n"
    "            if(IsBrowsed(p))RefreshSuggestions();\n"
    "            if(Product==null)return;\n"
    "            int i=p.Market.Index,j=p.Account==\"A\"?0:1;\n"
    "            bool queryActive=first!=null||IsActiveQueryStatus(status[i,j])||(i==2&&pddScans[j]!=null&&pddScans[j].Pending);\n"
    "            // Browse pane idle navigation only refreshes suggestions; do not silently overwrite unconfirmed quotes.\n"
    "            if(IsBrowsed(p)&&!queryActive)return;\n"
    "            int serial=++scans[i,j],version=lookupVersion;var product=Product;ulong document=p.DocumentId;"
)
if old2 not in text:
    raise SystemExit("anchor2 missing")
text = text.replace(old2, new2, 1)
path.write_text(text, encoding="utf-8")
print("OK patched")
assert "IsActiveQueryStatus" in text and "queryActive" in text
