# 南岛常用目的地坐标（生产补数据）2026-11-26 晚

## 需求

用户：帮我生成这些地点的数据库数据，以及补充用的数据库脚本，用于存入生产环境。路线图要有坐标的目的地才画得出来，现有活动库目的地都没坐标。

## 发布文件（`release/`，新文件名）

- `trailink-destinations-20261126.sql`：44 个南岛常用地点的中英文名和坐标，加上判断规则。
- `apply-destinations-20261126.sh`：
  - 默认只预览，不写入；加 `--apply` 才写入。
  - 先检查目的地表已有经纬度两列（要先执行 `apply-schema-20261126.sh`），没有就停下。
  - 前后打印目的地数、有坐标的个数、订单数（应不变），以及 7 个常用地点（应仍为 7 个、没有坐标）。
  - 可以重复执行。

## 规则（只动 `destinations` 表）

1. 已有目的地中文名或英文名完全相同（不分大小写、去掉首尾空格）、还没有坐标：补上坐标。
2. 完全相同但已经有坐标（有人在活动库里定过位）：不动，不覆盖人工定位。
3. 没有完全相同、但有名字相近的（互相包含，如「普卡基湖拍照点」和「普卡基湖」）：不动、也不新建，列出来让人确认，免得建出重复的目的地。确认后可以在活动库里给那个目的地点「定位」，或者告诉我再出一版。
4. 都没有：新建这个目的地（带坐标，`created_by_user_id` 为空，和 7 个常用地点一样）。

7 个常用地点（`mark` 不为空）不参与，坐标在代码里。奥马鲁、库克山、米尔福德峡湾的坐标也在代码里，不在这份名单里。

## 地点和坐标

坐标精确到城镇或景点入口，约几百米，够路线图用。

- 城镇：取 GeoNames（CC BY 4.0，https://www.geonames.org），npm 包 `browser-geocoder-geonames` 里的数据，geohash 6 位。核对过和代码里已有的天气地点坐标一致，例如皇后镇 −45.030 / 168.668。
- 景点：
  - 神奇峡湾：游船码头 Deep Cove，Wikipedia；
  - 普卡基湖：南端游客中心，DOC / Rankers；
  - 薄饼岩：Wikipedia；
  - 莫拉基大圆石：Whitestone Geopark；
  - 凯特里特里：Wikipedia。
- 中文名用国内旅行社常见译名。和订单里写法不同时，AI 识别路线时会按英文名对上（地点名单给 AI 的有中英文名）。

| 中文名 | 英文名 | 纬度 | 经度 | 来源 |
|---|---|---|---|---|
| 格林诺奇 | Glenorchy | -44.8489 | 168.3820 | GeoNames |
| 箭镇 | Arrowtown | -44.9368 | 168.8104 | GeoNames |
| 卡德罗纳 | Cardrona | -44.8819 | 168.9972 | GeoNames |
| 克伦威尔 | Cromwell | -45.0357 | 169.1949 | GeoNames |
| 克莱德 | Clyde | -45.1840 | 169.3158 | GeoNames |
| 亚历山德拉 | Alexandra | -45.2499 | 169.3707 | GeoNames |
| 金斯顿 | Kingston | -45.3323 | 168.7115 | GeoNames |
| 马纳普里 | Manapouri | -45.5685 | 167.6129 | GeoNames |
| 神奇峡湾 | Doubtful Sound | -45.4500 | 167.1500 | Wikipedia: Deep Cove 游船码头 45°27′S 167°09′E |
| 普卡基湖 | Lake Pukaki | -44.1841 | 170.1507 | DOC/Rankers: 湖南端游客中心旁 |
| 特威泽尔 | Twizel | -44.2557 | 170.0958 | GeoNames |
| 奥马拉马 | Omarama | -44.4864 | 169.9640 | GeoNames |
| 费尔利 | Fairlie | -44.1019 | 170.8319 | GeoNames |
| 杰拉尔丁 | Geraldine | -44.0909 | 171.2494 | GeoNames |
| 蒂马鲁 | Timaru | -44.3985 | 171.2494 | GeoNames |
| 阿什伯顿 | Ashburton | -43.8986 | 171.7328 | GeoNames |
| 梅斯文 | Methven | -43.6349 | 171.6449 | GeoNames |
| 阿卡罗阿 | Akaroa | -43.8052 | 172.9633 | GeoNames |
| 利特尔顿 | Lyttelton | -43.6020 | 172.7216 | GeoNames |
| 汉默温泉 | Hanmer Springs | -42.5143 | 172.8204 | GeoNames |
| 亚瑟隘口 | Arthur's Pass | -42.9483 | 171.5680 | GeoNames |
| 格雷茅斯 | Greymouth | -42.4649 | 171.2054 | GeoNames |
| 霍基蒂卡 | Hokitika | -42.7176 | 170.9637 | GeoNames |
| 薄饼岩 | Pancake Rocks | -42.1139 | 171.3261 | Wikipedia: Pancake Rocks, Punakaiki |
| 西港 | Westport | -41.7508 | 171.6010 | GeoNames |
| 弗朗茨约瑟夫 | Franz Josef | -43.3878 | 170.1837 | GeoNames |
| 福克斯冰川 | Fox Glacier | -43.4647 | 170.0189 | GeoNames |
| 哈斯特 | Haast | -43.8821 | 169.0521 | GeoNames |
| 默奇森 | Murchison | -41.8002 | 172.3370 | GeoNames |
| 尼尔森 | Nelson | -41.2729 | 173.2819 | GeoNames |
| 莫图依卡 | Motueka | -41.1356 | 173.0182 | GeoNames |
| 凯特里特里 | Kaiteriteri | -41.0370 | 173.0170 | Wikipedia |
| 布莱尼姆 | Blenheim | -41.5146 | 173.9520 | GeoNames |
| 皮克顿 | Picton | -41.2894 | 174.0070 | GeoNames |
| 莫拉基大圆石 | Moeraki Boulders | -45.3475 | 170.8261 | Whitestone Geopark: 45°20′50.8″S 170°49′34.0″E |
| 因弗卡吉尔 | Invercargill | -46.3980 | 168.3490 | GeoNames |
| 布拉夫 | Bluff | -46.6013 | 168.3380 | GeoNames |
| 斯图尔特岛 | Stewart Island | -46.8979 | 168.1293 | GeoNames: Oban（岛上唯一的镇） |
| 戈尔 | Gore | -46.1014 | 168.9423 | GeoNames |
| 巴尔克卢萨 | Balclutha | -46.2332 | 169.7552 | GeoNames |
| 奥瓦卡 | Owaka | -46.4474 | 169.6674 | GeoNames |
| 拉姆斯登 | Lumsden | -45.7333 | 168.4479 | GeoNames |
| 里弗顿 | Riverton | -46.3486 | 168.0194 | GeoNames |
| 库罗 | Kurow | -44.7336 | 170.4694 | GeoNames |

## 演练（沙箱，不碰任何真实库）

用迁移到最新的空库，另外放 5 个已有目的地：

- 「格林诺奇」：没坐标；
- 英文名「 twizel 」：大小写不同、带空格，没坐标；
- 「普卡基湖拍照点」；
- 「箭镇 / Arrowtown」：已有坐标 −44.9 / 168.8；
- 一个无关的目的地。

结果：

- 预览：补坐标 2（格林诺奇、Twizel）、已有坐标不动 1（箭镇）、相近不动 1（普卡基湖 ↔ 普卡基湖拍照点）、新建 40；库里什么都没变。
- `--apply`：目的地 12 → 52 个，有坐标 1 → 43 个；箭镇还是原来的坐标；普卡基湖拍照点没动；常用地点 7 个、没有坐标；订单数不变。
- 再执行一次 `--apply`：43 个「已有坐标，不动」，没有新增。
- 中途发现并修好：`similar` 是 PostgreSQL 保留字，列名改成 `similar_names`。

## 发布步骤

在 `apply-schema-20261126.sh` 之后执行（`update-trailink-20261126.sh` 前后都可以）：

1. 上传 `trailink-destinations-20261126.sql`、`apply-destinations-20261126.sh` 到服务器家目录。
2. `sh apply-destinations-20261126.sh`：先看预览，特别是「有相近的名字，不动，请确认」那几行。
3. 没问题再 `sh apply-destinations-20261126.sh --apply`，看最后的计数：订单数前后一样，常用地点 7 个。

写入前建议先跑一次备份（`trailink-backup.sh`）。

这一步按用户这次的要求改动生产库的数据，只增加和补全目的地，不改、不删任何已有内容。代码未提交，由用户提交推送。
