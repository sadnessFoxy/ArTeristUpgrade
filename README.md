<div align="center">

# AR Tetris

**Xếp gạch trên màn hình hoặc ngay trên mặt bàn thật bằng AR, giao diện neon pixel, có bảng xếp hạng online.**

![Unity](https://img.shields.io/badge/Unity-6000.5-000000?logo=unity&logoColor=white)
![C#](https://img.shields.io/badge/C%23-239120?logo=csharp&logoColor=white)
![AR Foundation](https://img.shields.io/badge/AR%20Foundation-6.5-222222?logo=unity&logoColor=white)
![ARCore](https://img.shields.io/badge/ARCore-4285F4?logo=google&logoColor=white)
![Android](https://img.shields.io/badge/Android-3DDC84?logo=android&logoColor=white)
![FastAPI](https://img.shields.io/badge/FastAPI-009688?logo=fastapi&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-2496ED?logo=docker&logoColor=white)
![Railway](https://img.shields.io/badge/Railway-0B0D0E?logo=railway&logoColor=white)

</div>

## Giới thiệu

AR Tetris là game xếp gạch cho điện thoại Android, làm bằng Unity 6. Có thể chơi trên màn hình 2D thường, hoặc bật chế độ AR để đặt bảng chơi lên một mặt phẳng thật qua camera.

Game có ba chế độ chơi, giao diện neon với font pixel VT323, song ngữ Việt/Anh, và một bảng xếp hạng online vẫn chạy khi mất mạng. Trong chế độ Cổ điển, một mạng nơ-ron nhỏ chạy ngay trên máy để ước lượng độ nguy hiểm của bảng.

## Giao diện

<table>
  <tr>
    <td align="center"><img src="docs/screenshots/menu.jpg" width="200"><br><sub>Menu chính</sub></td>
    <td align="center"><img src="docs/screenshots/classic.jpg" width="200"><br><sub>Cổ điển: xóa 4 hàng</sub></td>
    <td align="center"><img src="docs/screenshots/puzzle.jpg" width="200"><br><sub>Xếp khối 8×8</sub></td>
    <td align="center"><img src="docs/screenshots/sprint.jpg" width="200"><br><sub>Đua 40 hàng</sub></td>
  </tr>
  <tr>
    <td align="center"><img src="docs/screenshots/modes.jpg" width="200"><br><sub>Chọn chế độ (AR)</sub></td>
    <td align="center"><img src="docs/screenshots/gameover.jpg" width="200"><br><sub>Kết thúc ván</sub></td>
    <td align="center"><img src="docs/screenshots/ranking.jpg" width="200"><br><sub>Bảng xếp hạng</sub></td>
    <td align="center"><img src="docs/screenshots/settings.jpg" width="200"><br><sub>Cài đặt</sub></td>
  </tr>
</table>

## Tính năng

- **Ba chế độ chơi**
  - *Cổ điển*: ba mức Dễ, Thường, Khó. Có bonus khi xóa nhiều hàng một lúc, cấp độ tăng dần và hiệu ứng trên bảng.
  - *Đua 40*: xóa 40 hàng nhanh nhất có thể.
  - *Xếp khối*: kéo khối vào lưới 8×8 để lấp đầy hàng hoặc cột. Thua khi không còn khối nào đặt vừa.
- **Chế độ AR**: dò mặt phẳng bằng AR Foundation/ARCore rồi đặt bảng chơi lên đó. Có hướng dẫn và gợi ý khi thiếu ánh sáng hoặc bề mặt khó nhận.
- **Bảng xếp hạng online**
  - Có xếp hạng riêng cho từng chế độ và độ khó. Dòng của bạn được tô sáng, và nếu bạn ngoài top 10 thì hạng của bạn vẫn hiện ở cuối.
  - Điểm tự gửi lên sau mỗi ván, không cần bấm gì.
  - Khi mất mạng, kỷ lục mới được lưu trên máy và tự gửi lại khi có mạng. Bảng xếp hạng lần trước vẫn xem được.
- **AI đánh giá bảng**: một mạng nơ-ron 20→24→12→1, huấn luyện bằng NumPy, chạy trực tiếp trong game để báo mức "rủi ro" của bảng hiện tại.
- **Hồ sơ người chơi**: điểm cao nhất, tổng thời gian chơi, số ván đã chơi.
- **Cài đặt**: âm thanh, rung, kiểu khối (2D hoặc 3D), ngôn ngữ (Tiếng Việt / English).

## Công nghệ sử dụng

<p align="center">
  <img src="https://skillicons.dev/icons?i=unity,cs,androidstudio,py,fastapi,postgres,docker,git,github&perline=9" alt="Unity, C#, Android, Python, FastAPI, PostgreSQL, Docker, Git, GitHub">
</p>

| Phần | Công nghệ |
|---|---|
| Game client | Unity 6 (6000.5.8f1), C#, uGUI, TextMesh Pro, Input System |
| Thực tế tăng cường | AR Foundation 6.5, Google ARCore, XR Plug-in Management |
| Giao diện | Phong cách neon tự vẽ, font pixel [VT323](https://fonts.google.com/specimen/VT323) (SIL OFL) |
| Máy học | Python, NumPy (huấn luyện); mô hình xuất ra JSON và chạy bằng C# trong game |
| Backend | Python, FastAPI, Uvicorn, psycopg 3 |
| Cơ sở dữ liệu | PostgreSQL 17 |
| Triển khai | Docker, Docker Compose, Railway |

## Kiến trúc

```
 Điện thoại Android (Unity)                          Railway
┌───────────────────────────────┐           ┌─────────────────────────┐
│  Game 2D / AR (AR Foundation) │   HTTPS   │  FastAPI (Docker)       │
│  CloudScores                  │ ────────► │  /v1/scores, /v1/names  │
│   ├─ hàng chờ khi offline     │           │  /v1/players (khôi phục)│
│   └─ bộ nhớ đệm xếp hạng      │ ◄──────── │          │              │
│  BoardRiskModel (MLP trên máy)│   JSON    │          ▼              │
└───────────────────────────────┘           │  PostgreSQL             │
                                            └─────────────────────────┘
```

## Chạy dự án

**Game**

1. Mở thư mục `AR-Tetris-master/` bằng Unity **6000.5.8f1**, cài kèm *Android Build Support*.
2. Lần mở đầu tiên, các bước dựng giao diện trong `Editor/AutoProjectFixes.cs` sẽ tự chạy.
3. Để chơi thử trong Editor, mở cảnh `Assets/Tetris Template/Scenes/GamePlay.unity` (2D) hoặc `AR.unity` (AR).
4. Để build APK, chuyển build target sang Android rồi chọn menu **AR Tetris → Build Demo APK**.

**Server bảng xếp hạng (trên máy)**

```bash
cd AR-Tetris-master
docker compose up --build -d --wait      # API tại http://127.0.0.1:8765
curl http://127.0.0.1:8765/health
```

Muốn deploy lên Railway thì xem [DEMO.txt](AR-Tetris-master/DEMO.txt).

**Kiểm thử tự động**

```bash
# Server: cần một PostgreSQL có thể xoá dữ liệu
docker run -d --rm -p 127.0.0.1:55432:5432 -e POSTGRES_PASSWORD=test postgres:17
cd AR-Tetris-master/cloud
pip install -r requirements-dev.txt
TEST_DATABASE_URL=postgresql://postgres:test@127.0.0.1:55432/postgres pytest -q
```

GitHub Actions tự chạy bộ test server ở trên mỗi lần push có sửa thư mục `cloud/` (`.github/workflows/server-tests.yml`).
Test của game nằm ở `Assets/Tetris Template/Editor/Tests`. Chạy trong Unity bằng **Window → General → Test Runner → EditMode → Run All**.

**Huấn luyện lại mô hình AI**

```bash
cd AR-Tetris-master
python ml/train_risk.py                  # ghi đè Assets/Tetris Template/Resources/BoardRiskModel.json
```

## Cấu trúc thư mục

```
AR-Tetris-master/
├── Assets/Tetris Template/
│   ├── Scripts/      # gameplay, trạng thái game, UI, Cloud (bảng xếp hạng)
│   ├── Editor/       # các bước dựng giao diện neon tự động
│   ├── Scenes/       # GamePlay.unity (2D), AR.unity
│   └── Sprites, Font, Audio, Prefabs
├── cloud/            # FastAPI + Dockerfile + railway.toml
├── ml/               # train_risk.py
└── compose.yaml      # API + PostgreSQL chạy trên máy
```

## Ghi công

Font VT323 của Peter Hull, phát hành theo giấy phép SIL Open Font License (`Assets/Tetris Template/Font/VT323-OFL.txt`).
