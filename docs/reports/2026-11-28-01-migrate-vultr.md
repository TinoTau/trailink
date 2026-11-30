# 迁移到 Vultr 悉尼 2026-11-28

## 需求

用户：GCP 美国节点慢，Oracle 免费 ARM 一晚上没抢到（而且免费机器闲置会被回收），改用付费机器，每月 20 纽币以内。

选定 Vultr 悉尼 `vc2-1c-2gb`：1 vCPU、2GB 内存、55GB SSD，每月 10 美元，没开自动备份。

- IP：45.32.241.92
- 系统：Ubuntu 24.04，x86 处理器，现有发布包可以直接用
- 用户电脑已能用密钥 `~/.ssh/trailink-oci` 以 root 登录

## 发布文件（`release/`，新文件名）

### `vultr-setup-20261128.sh`（新服务器，root，执行一次）

- 安装 docker.io、docker-compose-v2、cron。
- 没有交换空间时加 2GB 交换文件。
- ufw 启用时放行 22、80、443。
- root 有登录密钥时关闭 SSH 密码登录：写 `sshd_config.d/00-trailink.conf`，先 `sshd -t` 校验再 reload。
- 不碰数据，可以重复执行。

### `migrate-export-20261128.sh`（旧服务器 GCP）

1. 输入 yes 后，停掉 api、web。postgres 保持运行。
2. 只读导出数据库：
   - 每张表的行数、迁移记录；
   - `pg_dump -Fc`，用 `pg_restore -l` 校验。
3. 打包 api、web 用到的数据卷（照片、电子票、登录密钥、Caddy 证书）。
   - 用 postgres 自己的镜像执行 tar，带 `--numeric-owner`，不用另外下载镜像。
4. 打包 `~/trailink`：包括 compose、Caddyfile、claude.env、后端源码、前端文件，不含 `Trailink.Api.bak-*`。
5. 生成 `~/trailink-migrate-时间.tar`，里面带 SHA256。
6. 放弃迁移时，执行 `docker compose start api web` 就能恢复旧网站。

### `migrate-import-20261128.sh <迁移包>`（新服务器，root）

1. 校验 SHA256。
2. 解出 `~/trailink`，按原名还原数据卷。项目目录同名，所以数据卷名也一样。
3. 启动全新的 postgres，确认是空库后用 `pg_restore --exit-on-error` 导入。
4. 逐表核对行数、迁移记录，和旧服务器不一致就停下。
5. 构建 api，启动全部容器。在 web 容器里用 wget 访问 `http://api:8080/api/health`，再确认 api 读到了 AI 密钥。
6. 防覆盖：遇到下面任何一种情况都停下，不覆盖：
   - `~/trailink` 已存在；
   - 数据卷已存在且有内容；
   - 新库里已经有表；
   - 包校验失败。

## 演练（沙箱，真 Docker）

沙箱拉不到 Docker Hub 镜像，就用本机的 PostgreSQL 16 和 Python 做了一个替身镜像，冒充 `postgres:16` 和 `caddy:2-alpine`。

模拟的旧服务器和生产结构一样：

- `~/trailink` 目录，三个容器；
- override 引用 claude.env；
- 数据卷有 pgdata、appdata、dpkeys、caddy_data；
- 灌入本机开发库，27 张表、6122 张订单；
- 放了带中文名的电子票、属主 1654 的照片、登录密钥和证书。

结果：

- 导出：8.6MB 的包，包含 claude.env，不含旧源码备份。
- 模拟换机器：删掉旧容器和数据卷（只在沙箱里）。
- 导入：
  - 27 张表行数一致，迁移记录一致，最后一条是 `20261125205548_AddOrderRoutes`；
  - 三个数据卷的文件内容、属主、权限逐个一致；
  - api 健康接口正常，读到了 AI 密钥。
- 防覆盖四种情况（目录已存在、数据卷非空、库不空、包损坏）都按预期停下。
- 替身镜像的 wget 路径不对，所以健康检查改用 Python 访问，结果一致。真实 Caddy 镜像自带 wget，不受影响。
- 安装脚本没法在沙箱里跑 Ubuntu，只做了语法检查。

## 切换步骤（停机约 20～30 分钟，挑没人用的时候）

1. 新服务器：上传并执行 `vultr-setup-20261128.sh`，随时可以做，不影响线上。
2. 旧服务器：上传并执行 `migrate-export-20261128.sh`，从网页 SSH 下载生成的迁移包。
3. 用户电脑：用 scp 把迁移包和 `migrate-import-20261128.sh` 传到新服务器，然后执行导入脚本。
4. Cloudflare：把 `trailink.cc`（以及 www，如果有）的 A 记录改成 45.32.241.92，保持 DNS only。
5. 几分钟后 Caddy 自动申请证书。打开网站，登录，检查订单和照片。
6. 新服务器：装定时备份，用的是 `trailink-backup.sh`、`trailink-restore.sh`、`install-backup-cron-20261101b.sh`。
7. 如果 GCP 上还没发 20261126，就在新服务器上发：
   - `apply-schema-20261126.sh`
   - `update-trailink-20261126.sh`
   - `apply-destinations-20261126b.sh`
8. GCP 虚拟机先保持停机一两周，确认没问题后再删。

迁移完成后，`docs/ARCHITECTURE.md` 第 8 节的服务器描述要改成 Vultr。

这次迁移是用户要求的数据搬迁：数据库只做导出和导入，不改任何业务数据。代码未提交，由用户提交推送。

## 结果（2026-11-28 00:30）

- 用户在旧服务器执行导出，迁移包 7.5MB（`trailink-migrate-20261128-0015.tar`），传到新服务器后导入成功。
- Cloudflare 已切到 45.32.241.92，用户反馈网站明显变快。
- 旧服务器上已经发布过 20261126，所以新服务器上也是 20261126，不用再发一次。
- 已更新 `README.md` 和 `docs/ARCHITECTURE.md` 第 8 节里的服务器描述。
- 还要做：
  - 新服务器装定时备份；
  - 删掉用户电脑上的迁移包；
  - GCP 一两周后删除；
  - 如果城镇坐标（`apply-destinations-20261126b.sh`）还没执行，在新服务器上执行。
