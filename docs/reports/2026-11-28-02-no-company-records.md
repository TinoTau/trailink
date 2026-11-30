# 公司信息页加「无公司」2026-11-28

## 需求

用户：对于未分配公司的订单，也需要在公司页面展示出来，就显示在「无公司」的名下即可，展示逻辑与其他公司一致。

## 改动

### 后端（`CompanyDeskController`）

- `GET /api/company/orders`、`GET /api/company/orders/export`、`POST /api/company/orders/export` 的 `companyId` 改成可选，不传就是「无公司」（`CompanyId IS NULL`）。
  - 范围按「自己不是负责人的公司」：调度员、公司账户 desk / driver，司导 driver，all 一律 403。
  - 导出时「订单来源」写「无公司」。
- `GET /api/company` 多返回 `hasNoCompanyOrders`。条件和订单记录相同：没绑公司、有行程日，分给了自己（调度员、公司账户）或派给自己跑。
- 新测试 `Orders_without_company_are_listed_under_no_company`：
  - 下拉框要不要「无公司」：调度员、司导有，公司账户没有；
  - 调度员 desk、driver 两个范围；
  - 司导只看到派给自己的单，不能看 desk；
  - all 范围返回 403；
  - 公司下面不混进没绑公司的单；
  - 导出 2 条，订单来源写「无公司」；
  - 单子绑走后从「无公司」里消失，下拉框里也不再有「无公司」。

### 前端

- `currentCompany.ts`：
  - `NO_COMPANY_ID = 'none'`；
  - 本标签页记住是否停在「无公司」（`sessionStorage`），退出登录时清掉（`AuthContext`）。
- `api/auth.ts`：订单记录、导出、填表都用 `recordsQuery`，选「无公司」时不传 companyId。
- `CompanyPage`：
  - 下拉框最后加「无公司」。选了只显示订单记录，副标题是「没绑公司的订单」。
  - 不写进当前公司，派给调度等页面还用原来的公司。
  - 一家公司都没有、只有没绑公司的单时，直接停在「无公司」，并提示去申请公司。
- `CompanyOrderRecords`：
  - 「无公司」用自己的空表提示；
  - 长按菜单里的抢单状态和调度台一样，锁在自留。
- 生成的 API 类型只多了 `hasNoCompanyOrders` 一个字段。

## 验证

- 后端全量测试 164 个通过（含新测试）。`tsc -b` 通过，oxlint 没有新增警告。
- Playwright（桌面、手机）：
  - 调度员看到两张没绑公司的单，范围是「调度中 / 已接单」；
  - 司导只看到派给自己的那张；
  - 刷新后还停在「无公司」，切回公司照常；
  - 长按一行，抢单状态只有「调度自留」能点；
  - 点司导跳到调度台，再点返回，回来后还在「无公司」，同一行仍然选中；
  - 公司账户的下拉框里没有「无公司」；
  - 没加入公司的司导建了自建单以后，页面直接显示「无公司」和申请公司的提示；
  - 页面没有报错。
- 独立审查（子代理）：没有必须改的问题。
  - 已采纳：退出登录时清掉「无公司」选择；没加入公司时保留申请提示。
  - 没采纳：司导自己建的占位单要不要算进「无公司」，见下面待确认。

## 待用户确认

司导自己建的占位单（框选日期、不绑公司、派给自己）也会出现在这位司导的「无公司」里。按字面算是没绑公司的单，所以先保留；如果不想要，在两处查询里排除 `OrderRules.PlaceholderOf` 即可。

代码未提交，由用户提交推送；没有打包。上线时只需重建 api 和前端，没有数据库结构改动。

## 用户确认与打包（2026-11-28 01:02）

用户：任何人的自建单也算无公司，等拿到订单号或者详细行程以后再绑定公司也可以。所以现在的实现不用改。

用户要求打包前端准备发布。但前端依赖后端新加的 `hasNoCompanyOrders` 和「不传 companyId 就是无公司」，只发前端时「无公司」不会出现，所以 api 和前端一起打包。

`release/` 里三个文件，都是新文件名：

| 文件 | 内容 |
|---|---|
| `trailink-api-20261128.tar.gz` | 后端源码，和上一版一样不含 bin、obj、App_Data、Properties、appsettings.Development.json、.http，不含任何密钥；共 180 项 |
| `trailink-web-20261128.tar.gz` | 前端 dist，入口 `index-BhBSLk6i.js` |
| `update-trailink-20261128.sh` | 先确认最后一条迁移是 `20261125205548_AddOrderRoutes`（这一版不改结构，不对就停下，什么都不改），然后备份旧源码、保留 appsettings.Production.json、沿用 claude.env、重建 api、替换前端、检查接口 |

演练（假 docker、假 curl，用迁移到最新的空库）：

- postgres 连不上、迁移对不上时会停下，没有做任何改动；
- 正常时全流程通过：旧源码改名备份，保留了 appsettings.Production.json，前端入口是新的，各项接口检查都执行了。

发布步骤（新服务器 Vultr，root）：

1. `scp -i ~/.ssh/trailink-oci` 把三个文件传到 root 家目录。
2. `nohup sh update-trailink-20261128.sh > ~/update-20261128.log 2>&1 &`，然后 `tail -f ~/update-20261128.log`。
3. 浏览器强制刷新，打开公司信息页，看下拉框里有没有「无公司」。
