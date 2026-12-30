# Orbit Hunt — khai báo IAP trên App Store Connect

Đối chiếu mã nguồn và tài liệu Apple ngày **12/12/2026**. Bundle ID: **`com.vik.orbithunt`**.

Game dùng Unity IAP 5.6.2 và StoreKit 2 trên iOS 15 trở lên. Đối chiếu trạng thái sản phẩm và giá trong App Store Connect, rồi kiểm thử bằng sandbox. Chi tiết kỹ thuật nằm trong [IAP-Setup.md](IAP-Setup.md).

## Thông tin có thể điền ngay

Vào **Apps → Orbit Hunt → Monetization → In-App Purchases → +**, tạo từng sản phẩm theo bảng. Đây là vị trí tạo Consumable/Non-Consumable trong [hướng dẫn Apple](https://developer.apple.com/help/app-store-connect/manage-in-app-purchases/create-consumable-or-non-consumable-in-app-purchases/).

| Trường | No Ads | 1,000 Gold |
| --- | --- | --- |
| Type | **Non-Consumable** | **Consumable** |
| Reference Name | `Orbit Hunt - No Ads` | `Orbit Hunt - 1,000 Gold` |
| Product ID — phải khớp tuyệt đối | `com.vik.orbithunt.no_ads` | `com.vik.orbithunt.gold_1000` |
| Localization | English (U.S.) | English (U.S.) |
| Display Name | `No Ads` | `1,000 Gold` |
| Description | `Remove auto ads; reward videos stay optional.` | `Add 1,000 Gold to your balance.` |
| Giá | Chủ ứng dụng chọn trong App Store Connect | Chủ ứng dụng chọn trong App Store Connect |
| Quyền lợi trong code | Tắt quảng cáo tự động; video nhận thưởng vẫn do người chơi chọn | Mỗi lần mua thành công cộng 1.000 Gold; được mua lại |

Hai tên dài 6/10 ký tự, hai mô tả dài 45/31 ký tự, đúng giới hạn tên 2–30 và mô tả tối đa 45. Product ID không sửa được sau khi lưu; cần kiểm tra kỹ trước khi tạo. Phải có ít nhất một ngôn ngữ. [Thông tin IAP của Apple](https://developer.apple.com/help/app-store-connect/reference/in-app-purchases-and-subscriptions/in-app-purchase-information/).

### Orbit Pass Premium

| Trường | Giá trị |
| --- | --- |
| Type | **Consumable** |
| Reference Name | `Orbit Hunt - Orbit Pass` |
| Product ID | `com.vik.orbithunt.orbit_pass` |
| Localization | English (U.S.) |
| Display Name | `Orbit Pass Premium` |
| Description | `Unlock Premium for one Orbit Pass season.` |
| Giá | **9,99 USD** tại Mỹ |

Giá tham chiếu là Food Pass trên App Store Mỹ. Game hiển thị giá bản địa do store trả về. [Food Hunt trên App Store Mỹ](https://apps.apple.com/us/app/food-hunt-pixel-puzzle/id6769314786) · [Đặt giá IAP](https://developer.apple.com/help/app-store-connect/manage-in-app-purchases/set-a-price-for-an-in-app-purchase)

## Phần còn phải hoàn tất trên tài khoản

- [ ] Kiểm tra **Paid Apps Agreement** đã có hiệu lực trong **Business**, hoàn tất các mục thuế/ngân hàng App Store Connect yêu cầu. IAP trả phí không hoạt động khi review nếu agreement chưa có hiệu lực. [Chuẩn bị IAP cho review](https://developer.apple.com/help/app-review/before-submitting-for-review/configure-in-app-purchases/).
- [ ] Tạo hoặc đối chiếu các Product ID và loại sản phẩm trong ứng dụng `com.vik.orbithunt`.
- [ ] Điền localization, chọn mức giá, lịch giá và các thị trường bán; kiểm tra các mục thiếu mà trang sản phẩm báo.
- [ ] Upload **App Review Screenshot** cho từng IAP: chụp Shop của bản build gửi review, thấy rõ gói và quyền lợi; dùng kích thước screenshot thiết bị được ứng dụng hỗ trợ. Ảnh này chỉ phục vụ review. [Quy định screenshot IAP](https://developer.apple.com/help/app-store-connect/reference/in-app-purchases-and-subscriptions/in-app-purchase-information/).
- [ ] Dán Review Notes ở dưới; đối chiếu lại đường mở Shop trên bản build cuối cùng.
- [ ] Chạy các ca sandbox bên dưới và lưu kết quả.
- [ ] Thêm IAP vào draft submission phù hợp. Apple yêu cầu sản phẩm đầu tiên của **từng loại** IAP đi kèm một app version mới. [Gửi IAP để review](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-in-app-purchase/).

Không cần chờ IAP được duyệt trước mới thử trong sandbox/review; vẫn phải cấu hình sản phẩm và tài khoản để store tải được chúng. [Apple: cấu hình sandbox trước review](https://developer.apple.com/help/app-review/before-submitting-for-review/configure-in-app-purchases/).

## Review Notes có thể sao chép

Đường truy cập bên dưới khớp mã nguồn: Home mở khi tiến trình đạt level 6 (hoàn thành level 5); chạm bộ đếm Gold/dấu **+** phía trên bên phải Home để mở Shop. Settings có Restore Purchases từ trước khi Home mở. Không cần tài khoản riêng trong game.

**No Ads**

```text
No game account is required. On a fresh install, complete campaign levels 1-5 to unlock Home at level 6. Finish or close any introduction/reward popup, then tap the Gold counter (+) at the top right of Home to open the Shop. Select No Ads and tap its price button.

This is a one-time non-consumable purchase. It removes automatic banner, interstitial, app-open, MREC and native ads. Optional rewarded videos remain available when the player chooses them.

Restore is available in the Shop. Restore Purchases is also available from the gear/Settings menu before Home is unlocked. After a successful purchase or restore, the Shop shows Owned.
```

**1,000 Gold**

```text
No game account is required. On a fresh install, complete campaign levels 1-5 to unlock Home at level 6. Finish or close any introduction/reward popup, then tap the Gold counter (+) at the top right of Home to open the Shop. Select 1,000 Gold and tap its price button.

This is a consumable purchase. Each successful purchase adds 1,000 Gold to the player's local balance and can be purchased again. Gold is used for in-game items. Restore does not restore previously consumed Gold or synchronize the Gold balance between devices.
```

**Orbit Pass Premium**

```text
Complete campaign level 24, then open Orbit Pass from Home and select Premium. The localized price opens the store checkout. Each purchase unlocks the Premium reward track and Bonus Bank for one season.
```

## Xác nhận trên TestFlight trước khi gửi review

TestFlight tự dùng môi trường sandbox cho IAP. Các tùy chọn thử thêm như lịch sử giao dịch có thể dùng Sandbox Apple Account theo [hướng dẫn TestFlight của Apple](https://developer.apple.com/help/app-store-connect/test-a-beta-version/testing-subscriptions-and-in-app-purchases-in-testflight). Sau khi sửa metadata, Apple lưu ý sandbox có thể mất tới một giờ để cập nhật. [Tạo IAP](https://developer.apple.com/help/app-store-connect/manage-in-app-purchases/create-consumable-or-non-consumable-in-app-purchases/).

| Ca kiểm thử | Kết quả cần có | Đã xác nhận trên thiết bị |
| --- | --- | --- |
| Mở Shop | Cả hai gói tải được, có giá/tiền tệ đúng | Chưa |
| Mua Gold hai lần | Mỗi giao dịch cộng đúng 1.000 Gold | Chưa |
| Mua No Ads | Hiện Owned; quảng cáo tự động dừng; video thưởng vẫn tùy chọn | Chưa |
| Hủy thanh toán / lỗi mạng | Không cấp hàng, không kẹt trạng thái mua | Chưa |
| Khởi động lại sau mua | No Ads và Gold đã cấp vẫn đúng, không cấp trùng | Chưa |
| Cài lại / Restore | Khôi phục No Ads bằng cùng tài khoản store; không cộng lại Gold đã consumed | Chưa |
| Thu hồi No Ads / thanh toán chờ | Thu hồi cập nhật sau fetch/restore thành công; chỉ cấp hàng khi giao dịch được xác minh | Chưa |
| Checkout và quay lại game | Quảng cáo không che màn hình thanh toán | Chưa |

Bản build phải dùng StoreKit 2; không cần thêm Google Play public key cho iOS. Chưa có backend đồng bộ ví hoặc xử lý hoàn tiền Gold phía server. Không khai báo tính năng đồng bộ Gold hay khôi phục Gold đã tiêu thụ trong nội dung App Store.
