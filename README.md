# Unity Meta Audit

Unity 项目资源元数据检查工具。面向多人协作、Git 提交前检查与资源迁移。只读扫描，不修改文件，不联网。

## 功能
- 检查 Assets 中缺失的 `.meta` 文件（包括目录）。
- 检查孤立 `.meta`、无效 GUID 和重复 GUID。
- 支持 JSON 输出，便于接入 CI。

## 使用
需要 Python 3.10 或更高版本，无第三方依赖。下载仓库后在终端执行：

```sh
python unity_meta_audit.py "D:/MyUnityProject/Assets"
python unity_meta_audit.py "D:/MyUnityProject/Assets" --json
python -m unittest discover -s tests -v
```

返回码：0 无问题；1 发现问题；2 参数或读取错误。请在 Unity 完成资源导入后执行。本工具不判断资源引用是否有效，不自动修复 GUID；隐藏路径、以 ~ 结尾的路径及符号链接不纳入审计。

## 贡献
欢迎提交可复现的测试用例和改进；不要上传商业游戏素材或内部项目数据。初始版本，尚未验证真实团队项目中的表现。

MIT License.
