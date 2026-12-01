# B?n giao: 33 mechanic c?a game m?y bay b?n pixel

C?p nh?t: 01/12/2026. D? ?n Unity: `Pixel Pantry`, repository `phuongch1996/flow2`, nh?nh `main`. C?c m? t? d??i ??y ???c kh?i ph?c t? danh s?ch thi?t k? ?? trao ??i v? ???c gi? l?i ?? ti?p t?c tr?n m?y kh?c.

## Quy t?c v? tr?ng th?i c?n nh?

- M?i m?y bay ch? mang **m?t mechanic**. M?t level c? th? ph?i h?p nhi?u mechanic tr?n c?c m?y bay ho?c pixel kh?c nhau. ?ng ???c xem l? v?t ch?a, n?n m?y bay b?n trong c? th? mang m?t mechanic ri?ng.
- Ch? ?? game l? m?y bay b?n pixel. M?t m?y bay d?ng s? ??n ghi tr?n block, m?u ??n theo m?u m?y bay; khi h?t ??n m?y bay r?i m?n. Win ch? hi?n sau khi m?c ti?u v? ??n/hi?u ?ng ?ang x? l? ?? ho?n t?t.
- Danh s?ch 33 m?c b?n d??i l? **b?n thi?t k? ?? xu?t**, kh?ng ph?i x?c nh?n r?ng t?t c? ?? ???c tri?n khai ho?c gi?ng APK 0.64. M?c ?? xu?t kh?ng ??ng nh?t v?i l?ch level APK trong `Assets/Resources/FoodHuntMechanics064.txt`.
- APK hi?n l?u l?ch 2.000 m?n. T?i nguy?n v? code li?n quan: `Assets/PantryCampaign.cs`, `Assets/PantryMechanics.cs`, `Assets/PantryGameplay.cs`, `Assets/PantryCampaignBoard.cs`, `Assets/PantryWoodMechanic.cs`, v? c?c `Assets/Resources/Pantry*.txt`.
- 10 mechanic ban ??u ?? ???c x? l? m?t ph?n/tr?ng t?m trong Campaign: m?y bay b? ?n, LINK, pixel b? ?n, ch?a kh?a/kh?a, m?y bay ??ng b?ng, ?ng, c?ng t?c, k?p, cung/nh?n v? l?a/b?ng. M? t? ??y ?? theo b?n thi?t k? b?n d??i; kh?ng suy ra m?i chi ti?t APK ?? ???c x?c minh.
- ?? b? sung pixel l?n (?? xu?t m?c 71), ??i ch? (m?c 91), nguy?n r?a (m?c 151), g? v? b?a (m?c 181). M?c ??u trong APK kh?c: g?/b?a 56, ??i ch? 175, nguy?n r?a 241; c?c m?n g?c v?n ???c ?p d?ng theo d? li?u ?? tr?ch xu?t.
- Pixel l?n: ??c k?ch th??c/m?u/m?u t? APK; 209 m?n v? 597 kh?i trong d? li?u; m?i kh?i d?ng HP chung, b?n ?? m?i v?. V? tr? tranh t?o l?i g?n ??ng.
- ??i ch?: th?m m?t c?p h??ng d?n level 91; 3.116 c?p tr?n 380 m?n APK. Khi ch?n m?y bay kh?c th? t?ng c?p ??i v? tr?; l?y m?t chi?c th? chi?c c?n l?i h?t li?n k?t. 16 c?p suy ra t? ? li?n k? v? d? li?u target kh?ng nh?t qu?n; 141 th?nh vi?n ???c g?n l?i khi t?ch mechanic. Th? t? v? v? tr? kh?ng ???c x?c nh?n gi?ng APK ho?n to?n.
- Nguy?n r?a: th?m level 151, c?n l?ch APK c? 275 m?n v?i 2.283 ngu?n. Hi?n quy ??nh ngu?n kh?a m?y bay ? hai c?t li?n k? c?ng h?ng; khi di chuy?n ho?c ch?n ngu?n th? c?p nh?t l?i; n?u ch?u nhi?u ngu?n ph?i tho?t t?t c? m?i h?t kh?a. Quy t?c n?y **ch?a ???c x?c minh b?ng gameplay APK**. 56 ngu?n ?? ???c g?n l?i do gi?i h?n m?t mechanic.
- G? v? b?a: th?m level 181 v? d? li?u APK 366 m?n, 411 t?m g?, 1.233 b?a. G? l? l?p ph?, kh?ng x?a pixel b?n d??i; b?a trong c?t ???c k?ch ho?t ?? gi?m HP t?m g?. Hi?n b?a ??nh l?n l??t t?m c?n t?n t?i ??u ti?n; v? tr?/t?m ???c ch?n v? timing ch?a ch?ng minh gi?ng APK. Level 181 m?i c? 1 t?m 3 HP v? 3 b?a. ?? ki?m tra c?u h?nh, b?n v? nhi?u t?m trong Unity batch; ch?a x?c nh?n Play Mode b?ng m?t hay ?? kh? n?ng gi?i cho t?t c? m?n.
- T?i m?t s? m?n, ?? tr?nh tr?ng mechanic, code thay m?y bay mang mechanic ho?c t?ch m?y bay, n?n kh?ng kh?ng ??nh s? block/??n t?ng block/v? tr? ??u gi?ng APK. T?ng ??n theo m?u ???c ki?m tra, c? ngo?i l? s? m?y bay ? c?c m?n 459, 558, 670, 776, 1027, 1687, 1872.
- Ki?m th? g?n ??y: batch Unity ki?m tra 2.000 m?n, c?c nh?m ?ng, kh?a, LINK, ??i ch?, nguy?n r?a, pixel l?n v? g?/b?a; c?c ki?m tra m? ph?ng kh?ng thay th? test Play Mode ho?c ??i chi?u tr?c ti?p APK. Kh?ng kh?ng ??nh mechanic ch?a tri?n khai ?? ho?n th?nh.
- Cam k?t l?m vi?c: r? c? Campaign, t??ng t?c v? tr?ng th?i hi?n th?; kh?ng b?o ho?n th?nh cho ph?n ch? c? demo. Khi tri?n khai ti?p, gi? d? li?u hi?n c?, ki?m tra c?c t??ng t?c v? n?u r? ?i?m ch?a x?c minh.

## Danh s?ch thi?t k? g?c

Dưới đây là **33 mechanic đề xuất** cho game máy bay bắn pixel, theo lịch mở đến level 1000. Đây là bản thiết kế để mình và bạn chốt trước khi làm; **không phải khẳng định cả 33 mechanic đã có trong game hoặc hoạt động đúng như APK**.

Quy tắc chung: **mỗi máy bay chỉ mang một mechanic**. Một màn có thể kết hợp nhiều mechanic trên những máy bay hoặc điểm ảnh khác nhau. Khi giới thiệu mechanic mới, màn đầu chỉ dùng mechanic đó với số lượng ít.

## Level 1–50: Làm quen

| STT | Mở ở level | Mechanic | Mô tả và cách hoạt động |
|---:|---:|---|---|
| 1 | **8** | **Máy bay bí ẩn** | Máy bay ở hàng chờ hiện dấu `?`, che màu và số đạn. Khi lên đầu cột, màu và số đạn được lộ ra; sau đó người chơi chọn như máy bay bình thường. |
| 2 | **16** | **Máy bay liên kết** | Hai máy bay nối với nhau thành một cặp. Cả hai phải ở đầu cột và khay phải có ít nhất **2 ô trống**; chọn một máy bay sẽ đưa cả hai lên khay cùng lúc. |
| 3 | **24** | **Pixel bí ẩn** | Một số điểm trong tranh che màu bằng dấu `?`. Khi điểm đó lộ ra ngoài và có thể bị bắn, màu thật xuất hiện; người chơi dùng máy bay màu tương ứng để phá. |
| 4 | **32** | **Chìa khóa và khóa** | Máy bay bị khóa không thể chọn. Trên tranh có chìa khóa mang mã hoặc màu tương ứng; bắn trúng chìa sẽ giảm bộ đếm khóa, về 0 thì máy bay mở khóa. |
| 5 | **40** | **Máy bay đóng băng** | Máy bay có bộ đếm băng. Mỗi lần người chơi đưa một máy bay khác lên khay, bộ đếm giảm 1; một lượt chọn cặp LINK tính là **1 lần chọn**. Khi bộ đếm về 0, máy bay được giải phóng. |

## Level 51–150: Bắt đầu tính thứ tự

| STT | Mở ở level | Mechanic | Mô tả và cách hoạt động |
|---:|---:|---|---|
| 6 | **51** | **Ống chứa máy bay** | Một ống nằm trong cột và chứa nhiều máy bay. Khi ống lên đầu cột, máy bay bên trong lần lượt xuất hiện; phải lấy máy bay hiện tại trước khi máy bay tiếp theo được đưa ra. |
| 7 | **71** | **Pixel lớn** | Một khối chiếm nhiều ô trên tranh nhưng được tính là một mục tiêu có nhiều HP. Máy bay đúng màu phải bắn đủ số lần hiển thị để phá khối; mỗi phát tiêu hao 1 đạn. |
| 8 | **91** | **Máy bay đổi chỗ** | Hai máy bay được nối bằng biểu tượng đổi chỗ. Sau mỗi lượt chọn một máy bay khác, cặp này hoán đổi vị trí trong hàng chờ. Người chơi cần quan sát thứ tự màu trước khi chọn. |
| 9 | **111** | **Máy bay công tắc** | Máy bay có hai trạng thái `MỞ` và `ĐÓNG`; chỉ chọn được khi mở. Sau mỗi lượt đưa máy bay khác lên khay, trạng thái đảo một lần. |
| 10 | **131** | **Kẹp mở ô khay** | Một ô trên khay bị khóa và kẹp nằm trong một cột chờ. Khi kẹp lên đầu cột, chạm vào kẹp để mở ô; kẹp biến mất và không chiếm ô khay. |

## Level 151–300: Kết hợp có kiểm soát

| STT | Mở ở level | Mechanic | Mô tả và cách hoạt động |
|---:|---:|---|---|
| 11 | **151** | **Máy bay nguyền rủa** | Một máy bay nguồn gây khóa lên một hoặc nhiều máy bay được đánh dấu. Khi người chơi đưa máy bay nguồn lên khay, lời nguyền biến mất và các máy bay bị ảnh hưởng có thể được chọn. |
| 12 | **181** | **Gỗ và búa** | Một phần tranh bị gỗ che. Búa xuất hiện trong hàng chờ; khi búa lên đầu cột và được kích hoạt, nó phá phần gỗ được chỉ định, làm lộ các điểm màu bên dưới. |
| 13 | **211** | **Hang chứa pixel** | Hang chứa một danh sách điểm màu chưa xuất hiện trên tranh. Khi các điểm bao quanh được dọn theo điều kiện của hang, hang mở và thả các điểm bên trong; máy bay cùng màu tiếp tục bắn chúng. |
| 14 | **241** | **Băng trên tranh** | Một lớp băng che một nhóm pixel. Người chơi bắn các điểm có thể tiếp cận quanh lớp băng để phá đủ số lớp; sau đó các điểm màu bên trong được lộ ra. Số lớp còn lại được hiển thị trên băng. |
| 15 | **271** | **Ghép ba máy bay** | Ba máy bay cùng màu được đánh dấu ghép. Khi cả ba lên đầu cột, chọn một chiếc để ghép thành một máy bay; số đạn của máy bay mới bằng tổng đạn của ba chiếc và cần **1 ô khay trống**. |

## Level 301–1000: Mở rộng và biến thể

| STT | Mở ở level | Mechanic | Mô tả và cách hoạt động |
|---:|---:|---|---|
| 16 | **301** | **Máy bay cung và nhện** | Nhện nằm trên tranh và có HP riêng. Chỉ máy bay cung mới nhắm được nhện; mỗi phát giảm 1 HP. Phá nhện sẽ mở phần tranh hoặc đường tiếp cận mà nó che. |
| 17 | **341** | **Máy bay tự động** | Khi lên đầu cột và có ô khay trống, máy bay tự bay lên khay mà người chơi không cần chạm. Nếu khay đầy, nó chờ; ngay khi có ô trống, nó được đưa lên. |
| 18 | **381** | **Hồ nước** | Một vùng nước chiếm chỗ trên tranh và cản đường tiếp cận. Người chơi cần dọn pixel theo hướng khác để mở đường đến những điểm phía sau. Hồ tự nó không tiêu hao đạn. |
| 19 | **421** | **Máy bay lửa và tường băng** | Tường băng là chướng ngại riêng có HP. Chỉ máy bay lửa mới phá được tường; khi HP về 0, các điểm màu hoặc lối đi phía sau được giải phóng. |
| 20 | **461** | **Máy bay bị bọc** | Máy bay bị bọc không thể chọn. Một vật cắt xuất hiện trong màn; sau khi vật này được kích hoạt, lớp bọc biến mất và máy bay hoạt động bình thường. |
| 21 | **501** | **Chìa khóa ẩn** | Chìa khóa nằm dưới một điểm bí ẩn. Khi điểm được tiếp cận, chìa khóa lộ ra; bắn điểm đó sẽ thu chìa và mở khóa tương ứng. |
| 22 | **541** | **Dây leo** | Dây leo phủ lên nhiều điểm trong tranh và có gốc được đánh dấu. Người chơi phá gốc hoặc các đoạn theo bộ đếm của dây; khi dây bị phá, những điểm phía dưới lộ ra. |
| 23 | **581** | **Sâu pixel** | Một con sâu gồm đầu và nhiều đoạn cùng thuộc một đối tượng. Bắn đúng màu vào phần đang lộ sẽ giảm HP; khi hết HP, sâu biến mất và giải phóng vùng tranh bị chiếm. |
| 24 | **621** | **Super Cave** | Hang lớn có khóa tiến độ và nhiều nhóm điểm màu bên trong. Khi đạt điều kiện mở hiển thị trên hang, các nhóm điểm lần lượt xuất hiện; người chơi cần chừa máy bay phù hợp để dọn chúng. |
| 25 | **661** | **Thùng pixel** | Thùng có màu và bộ đếm. Máy bay cùng màu bắn thùng; khi bộ đếm về 0, thùng vỡ và giải phóng các điểm màu bên trong. |
| 26 | **701** | **Bộ thu máy bay** | Bộ thu yêu cầu một số máy bay hoặc một tổng số đạn nhất định. Khi máy bay đáp ứng điều kiện đi qua, bộ thu tăng tiến độ; đủ tiến độ thì bộ thu biến mất và mở phần phía sau. |
| 27 | **741** | **Pixel giáp** | Pixel có một lớp giáp trung tính ngoài màu chính. Phát đầu phá giáp; các phát tiếp theo của máy bay đúng màu phá phần pixel. Số HP hoặc biểu tượng giáp luôn được hiển thị. |
| 28 | **781** | **Băng chuyền cột** | Sau mỗi lượt chọn máy bay, những máy bay đứng trên đoạn băng chuyền dịch sang ô kế tiếp theo chiều mũi tên. Nếu ô đích đang bị chiếm hoặc bị khóa bởi chướng ngại, máy bay chờ tại chỗ. |
| 29 | **821** | **Cổng màu** | Cổng che một vùng tranh và có màu hoặc biểu tượng riêng. Người chơi phá các công tắc cùng mã đang nằm ngoài cổng; khi đủ công tắc, cổng mở và vùng phía sau mới có thể bị nhắm tới. |
| 30 | **861** | **Pixel bom** | Bom có màu riêng và được kích hoạt khi máy bay cùng màu bắn trúng. Bom phá một vùng nhỏ xung quanh; các điểm bị phá bởi vụ nổ phải được trừ đạn tương ứng khỏi ngân sách của từng màu để không tạo thừa đạn. |
| 31 | **901** | **Pixel đối xứng** | Hai pixel được nối bằng biểu tượng đôi. Khi một pixel bị phá, pixel còn lại cũng bị phá; hệ thống trừ đủ đạn của cả hai màu và không cho hai phát đạn cùng đặt trước một pixel. |
| 32 | **941** | **Máy bay bắn xuyên** | Máy bay đặc biệt có thể nhắm tới một điểm cùng màu đang bị che một lớp. Mỗi phát vẫn chỉ phá **một điểm và tiêu hao một đạn**; khả năng xuyên chỉ thay đổi việc chọn mục tiêu. |
| 33 | **981** | **Pháo đài lõi** | Một lõi lớn bị bảo vệ bởi nhiều bộ phận trên tranh. Phải phá các bộ phận bảo vệ trước; sau đó lõi mở, hiện HP và có thể bị máy bay đúng màu bắn. Khi lõi bị phá, các pixel còn lại vẫn phải được xử lý theo mục tiêu màn. |

Các mốc và cách hoạt động trên là **đề xuất thiết kế**. Một số tên được tham khảo từ dữ liệu APK, nhưng quy tắc chi tiết cần được xác minh thêm nếu mục tiêu là giống APK; các mechanic như **pixel giáp, băng chuyền, cổng màu, bom, đối xứng, bắn xuyên và pháo đài lõi** là ý tưởng mở rộng cho game của mình.

## B?n giao cho ng??i ti?p t?c

1. ??c b?ng tr?n c?ng y?u c?u m?i nh?t c?a ng??i d?ng tr??c khi thay ??i; kh?ng t? ? coi c?c m?c ?? xu?t ?? ???c ?p d?ng to?n b?.
2. D?ng `Assets/Resources/FoodHuntMechanics064.txt` ?? bi?t tag theo m?n g?c; c?c t?i nguy?n `PantryBigPixels.txt`, `PantrySwapPairs.txt`, `PantryCurseBoxes.txt`, `PantryWoodHammer.txt`, `PantryPipeGroups.txt` l? d? li?u tr?ch xu?t/bi?n ??i ?ang d?ng.
3. Tr??c khi h?a kh?p APK, ki?m tra s? pixel, s? m?u, ??n t?ng m?y bay, s? m?y bay, v? tr? v? behavior th?c t?. C?u tr?c tranh v? c?t hi?n ???c t?o l?i, kh?ng ph?i sao ch?p ch?nh x?c t?ng v? tr?.
4. Ng??i d?ng c?n vi?c tri?n khai ??y ??, kh?ng ch? m? t?. Khi y?u c?u m?t mechanic, ki?m tra c? Campaign, tutorial, booster, t??ng t?c c?c mechanic, ?i?u ki?n th?ng/thua, d? li?u m?n v? test c? ? ngh?a.
