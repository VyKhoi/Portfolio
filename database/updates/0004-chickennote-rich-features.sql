-- Update ChickenNote description across Sigma Cat facts, Experiences, and the Projects page
-- so visitors, Google, and Sigma Cat know it is a full real-time rich-text workspace (not a basic plain-text pad).

UPDATE "AssistantFacts" SET
  "ValueVi" = 'ChickenNote (note.dangvykhoi.com, không gian ghi chú online đa tính năng miễn phí) và website này, tự host trên server ở nhà',
  "ValueEn" = 'ChickenNote (note.dangvykhoi.com, a free real-time rich-text online workspace and notepad with no sign-up) and this website, self-hosted on his home server'
WHERE "Key" = 'sideProjects';

INSERT INTO "AssistantFacts" ("Id", "Key", "Label", "ValueVi", "ValueEn", "Order", "Enabled")
SELECT
  gen_random_uuid(),
  'chickennoteFeatures',
  'ChickenNote features',
  'Không chỉ là notepad chữ thuần: thanh công cụ mở rộng như Word (phông, màu, H1-H3, tìm/thay thế), bảng biểu, checklist, callout, màu & ảnh nền riêng từng tab (chỉnh độ mờ/nhòe), dán ảnh click tự do (tự nén WebP, xoá GPS, kéo/đổi cỡ), vẽ tay realtime, xuất PDF nhiều trang một chạm, gộp 3 chiều khi nhiều người cùng sửa, dùng offline PWA, mật khẩu mã, nhóm khoá mã hoá E2EE, link chia sẻ 1 tab, 6 ngôn ngữ (EN, ES, HI, JA, PT, VI) và chat Hỗ trợ trực tiếp qua Telegram',
  'Much more than a plain-text notepad: expandable Word-style ribbon (fonts, colors, sizes, H1-H3, quotes, alignment, spacing, Find & Replace), editable tables, checklists, callouts, custom per-tab color/gradient/wallpaper backgrounds with opacity and blur, free-click image paste (auto WebP, EXIF/GPS stripped, drag/resize), live freehand drawing, one-click multi-sheet A4 PDF export, SSE real-time 3-way merge co-editing, offline-first PWA, 3-day Trash/History, code password, E2EE locked groups, single-note view/edit share links, 5 themes, 6 auto-detected languages (EN, ES, HI, JA, PT, VI), and direct Telegram-bridged Support chat',
  10,
  true
WHERE NOT EXISTS (SELECT 1 FROM "AssistantFacts" WHERE "Key" = 'chickennoteFeatures');

UPDATE "Experiences" SET
  "Highlights" = ARRAY[
    'Không gian ghi chú online thời gian thực không cần tài khoản: thanh công cụ mở rộng như Word, bảng biểu, checklist, callout, tìm & thay thế.',
    'Màu & ảnh nền riêng từng tab (chỉnh độ mờ/nhòe), dán ảnh đúng vị trí click tự do (tự nén WebP, xoá GPS), vẽ tay và xuất PDF nhiều trang một chạm.',
    'Đồng bộ SSE gộp 3 chiều kể cả trên dòng có định dạng, dùng offline PWA, nhóm khoá mã hoá đầu cuối E2EE, link chia sẻ từng tab, 6 ngôn ngữ tự nhận diện và chat Hỗ trợ qua Telegram.',
    'Backend Go (0 thư viện ngoài) nhúng Vanilla JS, tự host trên server ở nhà bằng Docker.'
  ]::text[],
  "HighlightsEn" = ARRAY[
    'Real-time online workspace with no sign-up: expandable Word-style ribbon, tables, checklists, callouts, and Find & Replace.',
    'Custom per-tab backgrounds (colors, gradients, wallpapers with opacity/blur), free-click image placement (auto WebP, GPS stripped), freehand drawing, and one-click multi-sheet PDF export.',
    'SSE 3-way merge sync (even on formatted lines), offline-first PWA, E2EE locked groups, single-note share links, 6 auto-detected languages, and Telegram-bridged Support chat.',
    'Zero-dependency Go backend embedding vanilla JS, self-hosted at home with Docker.'
  ]::text[],
  "TechStack" = ARRAY['Go', 'JavaScript', 'SSE', 'PWA', 'E2EE', 'Docker', 'Linux']::text[]
WHERE "ProjectName" = 'ChickenNote';

UPDATE "Projects" SET
  "UpdatedAt" = now(),
  "Content" = $json${
    "year": "2026",
    "url": {
      "en": "https://note.dangvykhoi.com/",
      "vi": "https://note.dangvykhoi.com/vi"
    },
    "image": {
      "en": "/projects/chickennote-en.webp?v=2",
      "vi": "/projects/chickennote-vi.webp?v=2"
    },
    "thumb": {
      "en": "/projects/chickennote-en-800.webp?v=2",
      "vi": "/projects/chickennote-vi-800.webp?v=2"
    },
    "schemaType": "WebApplication",
    "ogImage": {
      "en": "/projects/chickennote-en-og.jpg?v=2",
      "vi": "/projects/chickennote-vi-og.jpg?v=2"
    },
    "copy": {
      "en": {
        "name": "ChickenNote",
        "kind": "Rich-text online workspace",
        "summary": "Free no-sign-up online workspace: Word-style formatting, tables, checklists, custom tab backgrounds, free-click images, drawing, offline sync, E2EE groups, and one-click PDF export.",
        "tagline": "More than a plain-text notepad — open any URL name for a full real-time workspace across desktop and phone.",
        "role": "Idea, product design, QA testing, self-hosted ops. Built rapidly with AI assistance.",
        "linkLabel": "Open ChickenNote",
        "sections": [
          {
            "title": "The problem",
            "text": "Moving notes, links, logs, or screenshots between computer and phone was always clumsy, and plain-text pads like Dontpad stop short as soon as you need formatting, tables, images, backgrounds, drawings, or offline reliability. I wanted something that opens in two seconds with zero sign-up yet still feels like a full modern workspace."
          },
          {
            "title": "What ChickenNote can do now",
            "text": "Open note.dangvykhoi.com/your-name and you get an instant multi-note workspace—no account, no email, synced live via SSE. Keep it minimal when taking quick notes, or expand the toolbar whenever you need rich document tools.",
            "points": [
              "Expandable Word-style ribbon: fonts, sizes, text colors, highlights, H1–H3, quotes, alignment, line spacing, sub/sup, case transform, Find & Replace, live word count.",
              "Editable tables (Tab navigation, add/delete rows & columns), interactive checklists, callout boxes, dividers, safe links, and developer log/JSON blocks.",
              "Custom per-tab backgrounds (Page BG): solid colors, gradient presets, or uploaded wallpaper images with adjustable opacity and blur sliders.",
              "Direct one-click multi-sheet PDF export generated in the browser: cover index plus one formatted A4 sheet per note tab.",
              "Free-click canvas for typing and pasting images right where you click (auto-compressed to WebP, EXIF/GPS removed, drag & resize, fullscreen view) plus live synced freehand drawing.",
              "Real-time multi-user editing with 3-way merge (even on formatted lines), offline-first PWA caching, 3-day Trash & History, and self-destruct TTL timers.",
              "Privacy & support: optional PBKDF2 code passwords, client-side E2EE locked groups, single-note view/edit share links, 5 themes, 6 languages with auto-detection (EN, ES, HI, JA, PT, VI), and direct Support chat with unread badge."
            ]
          },
          {
            "title": "How it was made",
            "text": "Zero-dependency Go backend (Clean Architecture, SSE, libwebp optimization) with embedded vanilla HTML/CSS/ES modules and client-side PDF generation—self-hosted on my home server via Docker, Nginx, Cloudflare, and automated GitHub Actions."
          },
          {
            "title": "What I learned",
            "points": [
              "Rich cross-feature interactions are the hardest part: concurrent 3-way merging on formatted lines, protecting tables/callouts during image pastes, undo/redo stacks, and offline resync.",
              "Free public apps need limits and privacy built in from day one: 30 MB per code, 90-day inactive cleanup, EXIF stripping, noindex workspaces, and E2EE groups.",
              "Shipping fast with AI still requires deep code review, multi-browser stress testing, and strict security boundaries."
            ]
          }
        ],
        "seoTitle": "ChickenNote — Free Online Notepad, Tables & PDF Export | Dang Vy Khoi",
        "seoDescription": "Free no-sign-up real-time workspace by Dang Vy Khoi: Word-style ribbon, tables, checklists, tab backgrounds, drawing, images, offline sync, E2EE groups, and PDF export.",
        "imageAlt": "ChickenNote: free real-time online rich-text notepad and workspace with tables, drawing, backgrounds, and PDF export"
      },
      "vi": {
        "name": "ChickenNote",
        "kind": "Không gian ghi chú đa năng",
        "summary": "Ghi chú online miễn phí không tài khoản: công cụ như Word, bảng, checklist, màu & ảnh nền từng tab, dán ảnh click tự do, vẽ tay, offline, E2EE và tải PDF nhiều trang.",
        "tagline": "Không chỉ là notepad chữ thuần — mở một tên URL là có ngay workspace thời gian thực cho máy tính và điện thoại.",
        "role": "Ý tưởng, thiết kế sản phẩm, kiểm thử và vận hành self-host. Có AI hỗ trợ viết code.",
        "linkLabel": "Mở ChickenNote",
        "sections": [
          {
            "title": "Vấn đề",
            "text": "Chuyển chữ, link, log hay ảnh chụp giữa máy tính và điện thoại luôn lỉnh kỉnh, còn mấy trang notepad chữ thuần như Dontpad thì thiếu hẳn định dạng, bảng biểu, ảnh, hình nền, vẽ tay hay khả năng dùng offline. Tôi muốn một công cụ mở lên trong 2 giây, không đăng ký nhưng đủ mạnh như workspace thật."
          },
          {
            "title": "ChickenNote hiện làm được gì",
            "text": "Mở note.dangvykhoi.com/ten-cua-ban là có ngay workspace nhiều note — không tài khoản, không email, đồng bộ tức thì qua SSE. Mặc định gọn gàng để ghi nhanh, bung thanh công cụ ra là có đầy đủ đồ chơi soạn thảo.",
            "points": [
              "Thanh công cụ mở rộng như Word: phông, cỡ chữ, màu chữ, highlight, H1–H3, trích dẫn, căn lề, giãn dòng, chỉ số trên/dưới, đổi hoa/thường, tìm & thay thế, đếm từ.",
              "Bảng biểu chỉnh sửa trực tiếp (Tab qua ô, thêm/xoá dòng cột), checklist tương tác, hộp lưu ý callout, đường kẻ, link an toàn và khối Log/JSON.",
              "Màu & ảnh nền riêng từng tab (Page BG): màu đơn, dải màu gradient hoặc ảnh tải lên kèm chỉnh độ mờ và độ nhòe.",
              "Xuất thẳng file PDF nhiều trang một chạm ngay trên trình duyệt: trang mục lục và mỗi tab một trang A4 gọn nét.",
              "Click tự do để gõ và dán ảnh đúng vị trí trỏ (tự nén WebP, xoá GPS, kéo & đổi cỡ, xem toàn màn hình) cùng tính năng vẽ tay đồng bộ trực tiếp.",
              "Sửa chung thời gian thực với gộp 3 chiều (kể cả trên dòng có định dạng), dùng offline PWA, Thùng rác & Lịch sử 3 ngày, hẹn giờ tự xoá.",
              "Bảo mật & hỗ trợ: mật khẩu mã PBKDF2, nhóm khoá mã hoá đầu cuối E2EE, link chia sẻ riêng từng tab (xem/sửa), 5 theme, 6 ngôn ngữ tự nhận diện (EN, ES, HI, JA, PT, VI) và chat Hỗ trợ trực tiếp báo tin chưa đọc qua Telegram."
            ]
          },
          {
            "title": "Cách làm",
            "text": "Backend Go không phụ thuộc thư viện ngoài (Clean Architecture, SSE, tối ưu WebP bằng libwebp) nhúng sẵn Vanilla HTML/CSS/ES modules và bộ xuất PDF chạy tại trình duyệt — tự host trên máy chủ tại nhà qua Docker, Nginx, Cloudflare và GitHub Actions."
          },
          {
            "title": "Điều rút ra",
            "points": [
              "Phần khó nhất là tương tác chồng chéo giữa các tính năng: gộp 3 chiều trên dòng có định dạng, dán ảnh cạnh bảng/callout, undo/redo và đồng bộ sau offline.",
              "Dịch vụ công khai miễn phí phải tính sẵn giới hạn và riêng tư: 30 MB mỗi mã, tự dọn sau 90 ngày, xoá GPS ảnh, noindex mọi mã và nhóm khoá E2EE.",
              "Dùng AI giúp làm rất nhanh, nhưng review sâu, test cực đoan nhiều trình duyệt và kiểm soát bảo mật vẫn là việc bắt buộc."
            ]
          }
        ],
        "seoTitle": "ChickenNote — Note online miễn phí có bảng, vẽ tay & xuất PDF | Đặng Vỹ Khôi",
        "seoDescription": "Workspace ghi chú online miễn phí không tài khoản của Đặng Vỹ Khôi: thanh công cụ như Word, bảng, checklist, nền từng tab, vẽ tay, offline, E2EE và xuất PDF nhiều trang.",
        "imageAlt": "ChickenNote: không gian ghi chú online miễn phí có bảng, hình nền, vẽ tay và xuất PDF nhiều trang"
      }
    }
  }$json$
WHERE "Slug" = 'chickennote';
