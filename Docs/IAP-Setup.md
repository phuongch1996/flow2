# Orbit Hunt — cấu hình IAP Android và iOS

Cập nhật ngày 12/12/2026. Project dùng Unity `6000.3.30f1` và Unity IAP `5.6.2`.

Code đã khai báo hai sản phẩm dưới đây. **Chưa xác minh trạng thái hiện tại của sản phẩm trên Google Play Console và App Store Connect; cần tạo hoặc đối chiếu cấu hình trước khi kiểm thử thanh toán trên thiết bị.** Tài liệu này không xác nhận đã kiểm thử sandbox hay đã phát hành IAP. Thông tin có thể sao chép vào App Store Connect và các mục còn phải hoàn tất nằm trong [AppStore-IAP-Checklist.md](AppStore-IAP-Checklist.md).

## Danh mục cần tạo trên cả hai store

Android package name và iOS bundle ID: **`com.vik.orbithunt`**.

| Tên hiển thị | Product ID trên Android và iOS | Loại | Quyền lợi |
| --- | --- | --- | --- |
| No Ads | `com.vik.orbithunt.no_ads` | Non-consumable | Tắt quảng cáo tự động: banner/collapsible, interstitial, app-open, MREC và native. Video nhận thưởng vẫn do người chơi chủ động chọn. |
| 1,000 Gold | `com.vik.orbithunt.gold_1000` | Consumable | Cộng 1.000 Gold cho mỗi giao dịch hợp lệ, có thể mua lại. |

Giữ nguyên chính tả và chữ hoa/thường của ID. Trên Google Play, tạo hai one-time products; code xử lý No Ads là non-consumable và Gold là consumable. **Không bật multi-quantity**: mỗi giao dịch hiện chỉ hỗ trợ một đơn vị của một sản phẩm.

Chọn giá, quốc gia bán, tên và mô tả trong từng store. Code không đặt giá tiền; shop hiển thị giá theo tiền tệ do store trả về. Không cần tạo subscription hay Battle Pass cho phần tích hợp này.

## Android

1. Mở ứng dụng `com.vik.orbithunt` trên Play Console, tạo hai sản phẩm ở bảng trên, đặt giá và bật trạng thái bán cho thị trường kiểm thử.
2. Lấy **RSA public licensing key dạng Base64** của đúng ứng dụng trong **Monetization setup**. Vị trí này được mô tả trong [hướng dẫn license key của Unity](https://docs.unity.com/en-us/iap/add-a-google-license-key-to-your-project).
3. Điền chuỗi đó vào `Assets/Resources/PantryIapSettings.json`:

   ```json
   {
     "googlePlayPublicKey": "BASE64_PUBLIC_LICENSING_KEY_CUA_UNG_DUNG"
   }
   ```

   Thay toàn bộ giá trị minh họa bằng key thật. Không dùng private key, file service-account JSON, Firebase API key hay AdMob ID. Bản Android từ chối khởi tạo mua hàng khi key trống hoặc không hợp lệ. File JSON này là cấu hình cho bộ xác minh receipt cục bộ của game; việc đặt key riêng trên Unity Dashboard phục vụ cấu hình/reporting của Unity.
4. Build bằng Android Build Support của Unity. Dùng tài khoản license tester và bản trên internal testing để kiểm thử luồng phân phối thực tế. Làm theo [hướng dẫn kiểm thử Play Billing](https://developer.android.com/google/play/billing/test) để dùng phương thức thanh toán thử nghiệm, tránh phát sinh giao dịch thật.

## iOS

1. Mở ứng dụng có bundle ID `com.vik.orbithunt` trong App Store Connect. Tạo No Ads kiểu **Non-Consumable** và 1,000 Gold kiểu **Consumable**, dùng đúng ID trong bảng.
2. Hoàn tất thông tin sản phẩm, giá, thị trường và các mục tài khoản còn thiếu. Paid Apps Agreement phải có hiệu lực để mua hàng hoạt động trong môi trường review. Xem [hướng dẫn chuẩn bị IAP cho sandbox/review của Apple](https://developer.apple.com/help/app-review/before-submitting-for-review/configure-in-app-purchases).
3. Giữ deployment target **iOS 15.0 trở lên** và **StoreKit 2**. Game không chấp nhận StoreKit 1; không cần điền Google Play public key cho bản iOS.
4. Kiểm thử trên thiết bị bằng Sandbox Apple Account hoặc bản TestFlight phù hợp. Xem [tổng quan sandbox của Apple](https://developer.apple.com/help/app-store-connect/test-in-app-purchases/overview-of-testing-in-sandbox/) và [cách tạo Sandbox Apple Account](https://developer.apple.com/help/app-store-connect/test-in-app-purchases/create-a-sandbox-apple-account).

## Hành vi trong game và giới hạn hiện tại

- Shop có giá từ store, trạng thái Owned, nút Restore dưới hai gói IAP và nút thử kết nối lại. Settings cũng có Restore Purchases để dùng trước khi Home/shop mở ở level 6.
- Chỉ cấp hàng sau khi giao dịch hợp lệ. Android kiểm tra chữ ký receipt bằng public key và kiểm tra thông tin ứng dụng/sản phẩm/giao dịch. iOS dùng giao dịch được StoreKit 2 xác minh. Unity mô tả hai cơ chế và giới hạn của xác minh cục bộ trong [Receipt validation](https://docs.unity.com/en-us/iap/receipt-validation).
- Lịch sử giao dịch đã cấp hàng và Gold được lưu cục bộ trước khi xác nhận với store. Một callback giao dịch bị gửi lại không được cộng Gold lần thứ hai trên cùng dữ liệu lưu.
- Restore khôi phục No Ads và tiếp tục xử lý giao dịch chưa hoàn tất. Nó **không khôi phục số dư Gold đã tiêu thụ, không đồng bộ Gold giữa các thiết bị**. Clear Data giữ quyền No Ads và lịch sử giao dịch, nhưng xóa Gold và tiến trình chơi.
- Khi mua hoặc restore, quảng cáo bị chặn để không che màn hình thanh toán. No Ads chỉ được cập nhật theo kết quả lấy quyền sở hữu thành công; lỗi mạng không tự xóa quyền đang lưu.
- Công cụ Test, Levels (chọn Campaign/Practice, nhập level/Go), Clear Data và bảng debug Mechanics/Numbers/Try rules chỉ được biên dịch trong Unity Editor. Tất cả player build Android/iOS, bao gồm TestFlight và Development Build trên thiết bị, đều loại bỏ các nút, popup và handler này. Settings tại Home tự thu gọn hàng Levels; Restore Purchases vẫn có trước khi Home mở ở level 6.
- Rate Us bị loại khỏi iOS theo cấu hình riêng; Android giữ chức năng này. Nút Try mechanic thuộc hướng dẫn gameplay của màn hiện tại, không phải công cụ chọn level tùy ý. FPS chỉ hiện trong Editor/Development Build, không có trong release submit.
- `Assets/Editor/PantrySubmitBuildChecks.cs` tự kiểm tra assembly Android/iOS ngay sau khi Unity biên dịch script và dừng build nếu phát hiện các member công cụ test đã liệt kê. Khi bổ sung công cụ test mới, tiếp tục đặt trong `UNITY_EDITOR` và cập nhật danh sách kiểm tra.
- Chưa có backend xác minh, sổ giao dịch dùng chung hay xử lý hoàn tiền Gold phía server. Receipt được kiểm tra cục bộ không thay thế việc bảo vệ số dư trên server. Nếu bổ sung tài khoản/ví dùng chung, cần chuyển xác minh và cấp Gold sang backend; xem [khuyến nghị Play Billing về xác minh giao dịch](https://developer.android.com/google/play/billing/security).

Luồng mã nguồn nằm ở `Assets/PantryIap.cs`, `Assets/PantryIapLedger.cs`, `Assets/PantryShop.cs` và các file `PantryAds`. Package được khóa trong `Packages/manifest.json`. Tham khảo [thiết lập Unity IAP](https://docs.unity.com/en-us/iap/set-up-in-app-purchasing) khi thay đổi package hoặc thêm sản phẩm.

## Các ca cần chạy trên sandbox trước phát hành

| Ca kiểm thử | Kết quả cần xác nhận |
| --- | --- |
| Tải sản phẩm | Cả hai sản phẩm hiển thị đúng giá và tiền tệ trên từng nền tảng. Key Android sai/trống hoặc sản phẩm chưa bán không mở được nút mua. |
| Mua Gold | Một giao dịch cộng đúng 1.000 Gold; mua lần kế tiếp cộng thêm 1.000; không cho multi-quantity. |
| Mua No Ads | Chuyển sang Owned; không xuất hiện banner, collapsible, app-open, interstitial, MREC/native, kể cả callback tải quảng cáo đến muộn. Reward video vẫn dùng được. |
| Hủy hoặc thanh toán thất bại | Không cấp hàng; UI thoát trạng thái đang mua và cho thử lại phù hợp. |
| Callback lặp / restart | Gửi lại cùng giao dịch hoặc tắt app giữa lúc cấp hàng và xác nhận: xử lý lại giao dịch còn pending mà không cộng Gold hai lần. |
| Restore / cài lại | Cùng tài khoản store khôi phục No Ads; lịch sử Gold đã consumed không cộng lại. Kiểm tra nút Restore trong Settings trước level 6. |
| Mất mạng | Thông báo lỗi/thử lại rõ ràng; No Ads đang lưu vẫn còn. Kết nối lại tiếp tục lấy sản phẩm và giao dịch. |
| Deferred / pending payment | Ask to Buy hoặc thanh toán chờ không cấp hàng sớm; khi được duyệt mới cấp đúng một lần; từ chối không cấp hàng. |
| Refund / revoke No Ads | Hoàn tiền kèm thu hồi quyền trong sandbox, sau đó fetch/restore thành công: No Ads không còn Owned và quảng cáo tự động được phép trở lại. Lỗi fetch không được coi là bằng chứng thu hồi quyền. |
| Quảng cáo và màn hình store | Không có quảng cáo phủ lúc mua/restore hoặc app-open ngay khi quay lại từ store. |
| Clear Data | Bị chặn trong lúc mua/restore; sau reset vẫn giữ No Ads và lịch sử giao dịch, Gold/tiến trình được đặt lại; callback cũ không cộng lại Gold. |

Editor Fake Store chỉ dùng để kiểm tra giao diện và callback trong Editor, không chứng minh kết nối Play Billing/StoreKit, cấu hình sản phẩm hay receipt thật đã hoạt động.

## Kiểm tra tự động đã chạy

Ngày 12/12/2026: chạy lại bộ kiểm tra IAP bằng Unity `6000.3.30f1`, đạt **88 assertions**, dùng mã IAP/ledger/quảng cáo thật và package IAP `5.6.2`; phần gameplay/config quảng cáo được thay thế trong project kiểm tra riêng. Không kết nối store và không phát sinh giao dịch.

Chạy lại bộ kiểm tra bằng:

```sh
python3 Tools/test-iap.py
```

Các ca bao gồm cấp Gold một lần, callback trùng, giao dịch không hợp lệ, tràn số, restore, thu hồi No Ads, reset tiến trình, dữ liệu lịch sử bị lỗi và chặn quảng cáo khi checkout. Log lưu tại `/private/tmp/orbit-hunt-iap-c85ffmyk/iap-checks.log` trong lần chạy này.

Ngày 12/12/2026: biên dịch toàn bộ C# release cho **Android và iOS** thành công trong bản sao riêng bằng Unity `6000.3.30f1`. `PantrySubmitBuildChecks.ValidateAssembly` xác nhận `Assembly-CSharp.dll` không còn các field/method Test, chọn level, Clear Data và bảng debug cũ; bản iOS cũng không còn Rate Us. Cùng bộ kiểm tra từ chối đúng assembly Editor còn chứa công cụ test trên cả hai nền tảng. Các hàm Settings, Shop, Restore, tutorial và tiếp tục chơi vẫn có trong assembly.

Log trong lần chạy này: `/private/tmp/orbit-hunt-release-check/android-submit-check.log` và `/private/tmp/orbit-hunt-release-check/ios-submit-check.log`. Đây là kiểm tra biên dịch script và bộ kiểm tra assembly, chưa chạy toàn bộ quy trình đóng gói APK/AAB/archive iOS mới, upload hay kiểm thử giao diện trên thiết bị.

Artifact đã có trong `Builds/TestFlight/1.0-3`: log xác nhận archive và upload build 3 thành công ngày 11/12/2026, có biên dịch plugin StoreKit 2. Đây là build trước khi bỏ công cụ Test; không phải bằng chứng giao dịch sandbox đã thành công. Bản sửa nút Test cần build/upload mới để xuất hiện trên TestFlight.
