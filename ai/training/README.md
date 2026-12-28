# Thí nghiệm luyện tiếng Anh

Các notebook chạy độc lập trên Kaggle với Internet. Bật GPU cho WavLM. Dùng phiên riêng tư và lưu từng phiên bản đầu ra riêng. `SMOKE=True` kiểm tra luồng trên mẫu nhỏ; chỉ dùng `smoke: false` khi báo cáo kết quả. Dữ liệu, từ vựng, trọng số và tệp ZIP giữ ngoài Git. Tôn trọng [điều khoản W&I+LOCNESS](https://www.cl.cam.ac.uk/research/nl/bea2019st/) cho nghiên cứu, giáo dục phi thương mại.

## Đối chứng

Thư mục [baseline](baseline/) giữ notebook, lịch sử và số liệu của hai lần fine-tune gốc. Mỗi `summary` ghi SHA-256 của trọng số để đối chiếu với bản lưu riêng.

| Mô hình | Tập đánh giá | Kết quả |
| --- | --- | --- |
| [WavLM Base+ đơn nhiệm](baseline/pronunciation-summary.json) | 2.500 câu SpeechOcean762 | MAE accuracy 0,8084 trên thang 0–10 |
| [GEC-T5 small](baseline/grammar-summary.json) | 747 câu JFLEG, 4 bản tham chiếu | GLEU gốc 43,5388; chuẩn hóa 60,5334 |

## Tái lập

1. [Phát âm đa nhiệm](kaggle-pronunciation-multitask.ipynb): giữ nguyên danh sách 2.000/500/2.500 câu và tách theo người nói. Lấy điểm cấp câu từ `train.json` và `test.json`. Tối ưu Smooth L1 có trọng số 0,5/0,25/0,25 cho độ chính xác, trôi chảy, ngữ điệu. Chọn epoch theo MAE độ chính xác trên dev. Trong `pronunciation-multitask.zip`, `delta_accuracy_mae` âm nghĩa là MAE giảm so với đối chứng.
2. [Phát hiện câu cần sửa](kaggle-grammar-classification.ipynb): so sánh TF-IDF + Logistic Regression, CNN, BiLSTM và BiLSTM + Attention với quy tắc luôn đề nghị sửa. Chú thích M2 có cả chính tả và dấu câu. Loại trùng câu nguồn, bỏ các nhãn xung đột; chia theo câu, không đảm bảo tách theo tác giả. Chọn mô hình, epoch và ngưỡng bằng F1 trên validation. Đánh giá riêng trên ABCN.dev. Dùng bản tách theo từ của TF-IDF (v2).
3. [Đánh giá kết hợp](kaggle-grammar-pipeline-evaluation.ipynb): gắn hai đầu ra riêng tư `grammar-finetune.zip` và `grammar-classification.zip`. So sánh GLEU của câu gốc, GEC-T5 trực tiếp và GEC-T5 có bộ lọc. Xem thêm số câu bị sửa khi cả bốn tham chiếu giữ nguyên và số câu bị bỏ qua khi cả bốn đều sửa. Đây là chỉ báo dựa trên tham chiếu, cần xem xét thủ công khi kết luận lỗi. Không dùng JFLEG để chọn ngưỡng.
4. [Fine-tune GEC-T5 có trọng số](kaggle-grammar-edit-aware.ipynb): bắt đầu từ checkpoint pretrained, giữ 33.738 cặp train và 4.376 cặp dev. Tăng trọng số gấp đôi ở vị trí cần sửa, gồm token ngay sau phần bị xóa. Chọn checkpoint theo loss dev thông thường. Giới hạn 8 epoch, dừng sau hai lần không cải thiện hoặc 9 giờ huấn luyện. Đối chiếu GLEU chuẩn hóa và GLEU gốc trên JFLEG. Tệp `grammar-edit-aware.zip` dùng chung định dạng với dịch vụ Python, phải giải nén vào thư mục riêng.

Chạy `python -m unittest discover -s ai/training` từ thư mục gốc để kiểm tra cấu trúc notebook, nhãn và tách từ mà không tải mô hình.

## Phạm vi trên web

[Dịch vụ Python](../service/README.md) nạp checkpoint cục bộ được cấu hình. Bộ lọc ngữ pháp chỉ dùng trong thực nghiệm. Người học có thể sửa bản chép lời trước khi kiểm tra câu; Whisper có thể làm mất hoặc tạo thêm lỗi. WavLM chỉ nhận âm thanh, chưa xác minh nội dung câu mẫu. Điểm phát âm và gợi ý ngữ pháp không được ghi vào sổ điểm.
