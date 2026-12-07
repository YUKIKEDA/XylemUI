# XylemUI：C#製デスクトップGUIフレームワーク 設計ドキュメント v1

現行仕様のみを記す。本ドキュメントは MoonBit 版の設計（外部レビュー第1〜7回を反映済み）を C# / .NET 前提に書き換えたものである。却下した代替案は [design-decisions.md](./design-decisions.md)、進捗は [roadmap.md](./roadmap.md)、判断の詳細は [adr/](./adr/)。

- [0. 目標](./design/00-goals.md)
- [1. 要件一覧（サマリ）](./design/01-requirements.md)
- [2. 全体アーキテクチャ：Fine-grained Reactive方式](./design/02-architecture.md)
- [3. レイアウトエンジン：統一ボックスモデル（Taffy方式）](./design/03-layout.md)
- [4. テキスト / 国際化](./design/04-text.md)
- [5. レンダリングアーキテクチャ：DisplayList + GPUバックエンド](./design/05-rendering.md)
- [6. ウィンドウ管理 / OS統合：プラットフォームごとのハイブリッド方針](./design/06-window.md)
- [7. 入力 / インタラクション](./design/07-input.md)
- [8. 未決定事項の決着（第2ラウンド）](./design/08-settled-questions.md)
- [9. 依存ライブラリとライセンス一覧](./design/09-dependencies.md)
- [10. 実装順序と技術スパイク](./design/10-implementation-order.md)
- [11. 受け入れ基準と実行モデル](./design/11-acceptance.md)
- [12. テスト基盤（XylemUI.Testing）](./design/12-testing.md)
- [13. デザインシステムと Gallery](./design/13-design-system.md)
