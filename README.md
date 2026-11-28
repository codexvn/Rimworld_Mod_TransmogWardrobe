# 幻化衣柜

[![License: CC BY-NC-SA 4.0](https://img.shields.io/badge/License-CC%20BY--NC--SA%204.0-lightgrey.svg)](https://creativecommons.org/licenses/by-nc-sa/4.0/)

[English](#english)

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

## English

Transmog Wardrobe is a companion mod for the Steam Workshop mod Transmog (Fork). It replaces the apparel list that opens from the Add button on the transmog tab with a graphical window where you pick an appearance by apparel layer and body part. Transmog itself is left unchanged; transmog data is still stored and rendered by Transmog.

### Features

The window has three columns. The left column filters every apparel item the pawn can wear by layer and by name; the number after a name is how many exist on the current map. The right column is a body diagram: left-click a body part to filter the list, right-click one to pick apparel directly. The middle column shows the result on the pawn and can be rotated, with the Selected list below it.

- Changes apply immediately, and all changes made while the window is open share a single Transmog undo step.
- Apparel that overlaps the layers of selected items is sorted after the other candidates and marked.
- The Selected list lets you adjust the color and style of each item; clicking an item removes it.
- The interface is available in Simplified Chinese and English.

### Requirements

| Mod | Required | Purpose |
|-----|----------|---------|
| Transmog (Fork) | Yes | Stores transmog data and renders the transmog appearance on the map |
| Harmony | Yes | Applies the rendering patches and the interception of the Add button |
| Choose Your Outfit | No | Provides the body diagram textures; without it there is no body diagram |

### Development

```bash
dotnet build
```

The build assembles a deployable mod folder in `publish/` (About / Languages / 1.7\Assemblies / LICENSE); linking it into the game's Mods folder is the recommended way to deploy it. The target is RimWorld 1.7 with Transmog (Fork) and Harmony.

The three reference paths in the project file point to the local game installation and the local Steam Workshop folder; change them when building on another machine.

### License

This repository as a whole is licensed under the [Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International License](https://creativecommons.org/licenses/by-nc-sa/4.0/) (CC BY-NC-SA 4.0), including files adapted from another project and files written for this project alike; the full text is in [LICENSE](LICENSE). The license allows anyone to use, modify and redistribute this mod under three conditions: redistributions must keep the attribution to and the copyright notice of the original author and state what was changed; the mod must not be used commercially; and adaptations must be released under CC BY-NC-SA 4.0 or a compatible license.

This mod is an adaptation of Choose Your Outfit by [OELS](https://github.com/oelsart/ChooseYourOutfit). The selection window, the body diagram interpreter and the polygon hit test were adapted from the 1.7 branch of the original work, which is itself licensed under CC BY-NC-SA 4.0; its ShareAlike clause requires adaptations to use the same license.

The repository keeps the notices of the original work in three ways: `LICENSE` reproduces the original copyright notice verbatim ahead of the license text and summarizes the changes; source files adapted from the original work state their origin in comments; and the built package ships with `LICENSE`.

GitHub's license detection recognizes only CC0, CC BY 4.0 and CC BY-SA 4.0 among the Creative Commons licenses, so the repository sidebar does not show the name of this license; the [LICENSE](LICENSE) file is authoritative. OELS is not involved in the development of this mod and does not provide support for it.

This mod does not redistribute any asset of Choose Your Outfit: the body diagram textures and outlines are read at runtime from an installed copy of Choose Your Outfit.
