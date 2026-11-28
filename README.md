# 幻化衣柜

[![License: CC BY-NC-SA 4.0](https://img.shields.io/badge/License-CC%20BY--NC--SA%204.0-lightgrey.svg)](https://creativecommons.org/licenses/by-nc-sa/4.0/)

为创意工坊 mod「Transmog (Fork)」制作的个人辅助 mod。它把幻化页「添加」按钮弹出的服装列表，换成按装备层级和身体部位挑选外观的图形化窗口；Transmog 本体不做任何改动，幻化数据仍然由 Transmog 保存和渲染。

## 功能

窗口分为三栏。左栏用装备层级和名称搜索筛选出这个殖民者能穿的服装，名称后的数字是本地图上现有的数量。右栏是身体线稿，左键部位筛选服装，右键部位直接挑选。中栏显示殖民者的实际效果，可以旋转，下方是「已选择」列表。

- 点选即时生效，一次打开里的全部修改只占 Transmog 的一层撤销记录。
- 与已选服装撞层的服装排在候选列表后面，并给出提示。
- 「已选择」列表里可以逐件调整颜色与风格，点击即可移除。
- 界面文案内置简体中文与英文双语。

## 依赖

| 依赖 | 是否必需 | 用途 |
|------|---------|------|
| Transmog (Fork) | 必需 | 保存幻化数据，并在地图上渲染幻化外观 |
| Harmony | 必需 | 挂接渲染补丁与「添加」按钮的拦截 |
| Choose Your Outfit | 可选 | 提供身体线稿的贴图，未安装时只是没有线稿 |

## 开发

```bash
dotnet build
```

产物组装到 `publish/`（About / Languages / 1.7\Assemblies / LICENSE），建议目录联接到游戏 Mods 目录。目标 RimWorld 1.7，需要 Transmog (Fork) 与 Harmony。

工程文件里的三个引用路径指向本机的游戏安装目录与创意工坊目录，换机器构建时需要改成对应的路径。

## 许可

本仓库作为整体采用[知识共享 署名-非商业性使用-相同方式共享 4.0 国际许可协议](https://creativecommons.org/licenses/by-nc-sa/4.0/)（Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International，简称 CC BY-NC-SA 4.0），不区分移植来的文件和自写的文件，协议全文见 [LICENSE](LICENSE)。该协议允许任何人使用、修改和再发布本 mod，但附带三项条件：再发布时必须保留对原作者的署名和版权声明，并注明做过的修改；不得将本 mod 用于商业目的；基于本 mod 的衍生作品必须继续采用 CC BY-NC-SA 4.0 或与之兼容的协议。

本 mod 采用这一协议的原因是它是 Choose Your Outfit（作者 [OELS](https://github.com/oelsart/ChooseYourOutfit)）的衍生作品。选择窗口、身体线稿的解释和命中判定这三部分代码移植自原作品的 1.7 分支，而原作品本身就采用 CC BY-NC-SA 4.0，协议中的「相同方式共享」条款要求衍生作品沿用同一协议。

仓库以下列三种方式保留对原作品的声明：`LICENSE` 文件在协议正文之前逐字保留了原作品的版权声明，并概述了本 mod 做过的修改；移植自原作品的源文件在注释中注明了来源；构建出的发布包随附 `LICENSE` 文件。

GitHub 的协议识别功能在知识共享协议中只识别 CC0、CC BY 4.0 和 CC BY-SA 4.0 三种，所以仓库页面的侧栏不会显示本仓库的协议名称，许可条款以 [LICENSE](LICENSE) 文件为准。OELS 不参与本 mod 的开发，也不为本 mod 提供支持。

本 mod 不分发 Choose Your Outfit 的任何素材，身体线稿的贴图和轮廓只在运行时从已安装的 Choose Your Outfit 中读取。
