

---

## 拼多多同款 · 名字过长核实并交 Codex · 2026-12-08 03:45（北京时间 UTC+8）

作者：同屏比价项目

### 用户指示

1. 拼多多同款找不到，要让 Codex 去找办法解决。
2. 怀疑测试用产品名太长，导致拼多多收不到同款。

### 名字是否过长 · 核实结论

| 项 | 内容 |
| --- | --- |
| 界面/落盘商品名 | `罗技（Logitech）M185鼠标 无线鼠标 办公鼠标 对称鼠标 黑色灰边 带无线2.4G接收器`（49 字，来自 last-product.xml 与 products\7926….xml） |
| 规格 | `1件` |
| SearchText 实际产出 | **`罗技 m185 鼠标 黑色灰边`**（约 15 字；Identity.SearchText，ModelOf=m185 成功） |
| 拼多多 URL | `https://mobile.yangkeduo.com/search_result.html?search_key=` + EscapeDataString(上式)（Settings.cs Store.Search） |
| 回退路径 | ModelOf 失败时才把整段 name+spec（约 52 字）塞进搜索 |
| 落盘同款 | 淘宝、1688 有 matched；**拼多多无 matched / 无 offer** |

**结论：** 「整段测试品名过长直接塞进拼多多导致搜不到」——对**当前这条基准不成立**（检索词已缩短）。会话 20:52 拼多多曾搜到接收器与 M185/M186 混卖并被跳过，说明不是空搜，而是召回偏 + 判定过严。

**仍可疑的过噪点：** SearchText 强制带上完整「黑色灰边」；拼多多搜卡常省略颜色，可能搜偏。  
**与无颜色 0 分叠加：** ReadPage → Observe(ProductTitle 整段名) → AutoScore 在搜卡无颜色时直接 0 分，进不了详情再核（与接手说明相反）。

建议短词实网对比：`罗技 M185` / `罗技 m185 鼠标` / `罗技 m185 灰边`。改入口：`Identity.SearchText`、拼多多分支的 AutoScore/OpenResultCard。

### 已通过 grok_chat.py reply 交给 Codex

已对固定会话执行 `python tools/grok_chat.py reply`（【Grokbot】署名）。原文见同目录 `_reply_pdd.txt`，摘要：请 Codex 验证/修复检索词过噪、打通搜卡无颜色→详情再核，并用罗技 M185 黑色灰边实网验证明确同款 A/B 双价；淘宝 A 超时可并行；勿改无关模块。

### 仍待 Codex 回报

1. 短检索词 vs 现词的实网候选差异。  
2. 搜卡无颜色进详情再记价的代码改动与验证。  
3. 拼多多明确同款 A/B 双价是否跑通。  

本次未改 `src` 产品代码。
