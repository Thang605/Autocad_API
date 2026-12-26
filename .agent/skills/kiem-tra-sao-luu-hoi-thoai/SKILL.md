---
name: kiem-tra-sao-luu-hoi-thoai
description: >-
  Use when the user asks to check Antigravity conversation backups for Autocad 2026_API, compare Dropbox copies across devices, or investigate missing replies, handoff details or drawing links.
---

# Kiểm tra sao lưu hội thoại dự án

## Overview
Tách ba câu hỏi: bản đã ghi có đọc được không, còn đủ thông tin để tiếp tục công việc không, và đã xác nhận đồng bộ trên máy khác chưa?

## Dependencies
Dùng `conversations` khi cần xác minh thông tin dự án và `automation` khi được hỏi về lịch, chỉ qua cách truy cập được phép. Nếu không xác minh được, nêu giới hạn; không mở rộng sang nhật ký khác.

## Quick Start
“Kiểm tra hội thoại dự án” → chỉ đọc; không tự chạy lại, sửa bộ lọc hay kích hoạt lịch.

## Workflow
1. Xác nhận đúng `Autocad 2026_API`, mã máy và mã hội thoại được phép. Nếu chưa xác định được nguồn, dừng trước khi đọc nội dung. Phân biệt số mã được phép với tổng số hội thoại thực có trong dự án.
2. Đối chiếu thời điểm, mã máy và mã dự án của báo cáo với phiên bản thực tế. Nếu báo cáo đã bị lượt sau thay thế, không dùng số liệu của nó để kết luận về lượt trước. Đếm riêng máy, hội thoại và phiên bản.
3. So cùng khoảng thời gian giữa nguồn được phép và bản lọc. Kiểm tra số lượt người dùng, đáp cuối, quyết định thiết kế và dấu hiệu bàn giao phù hợp. Không tính tin sau thời điểm lưu là bị mất; không coi mọi dòng phản hồi là một đáp cuối.
4. Nếu thiếu thông tin, thử bằng đường dẫn DWG/PDF giả không chứa bí mật. Nếu bộ lọc loại cả tin, báo rõ mất nội dung và đề nghị sửa riêng. Không tắt bảo vệ hoặc cho qua mọi liên kết dài. Khi được giao sửa, kiểm cả hai chiều: giữ thông tin kỹ thuật an toàn và tiếp tục chặn thông tin xác thực.
5. Báo ngắn bằng tiếng Việt: phạm vi, thời điểm, kết quả, phần thiếu và giới hạn xác minh. Chỉ dẫn tới bản được phép, không trích thông tin nhạy cảm.

## Common Mistakes
- Không coi mã thoát 0, tệp tồn tại hay số lỗi bằng 0 là bằng chứng bản lưu đầy đủ.
- Không suy ra lịch đang bật, máy khác đã nhận bản mới hoặc có thể phục hồi nguyên phiên chỉ vì thấy tệp trong Dropbox cục bộ.
