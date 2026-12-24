;; Vẽ nhanh 2D — APPLOAD sau khi đã nạp Civil3D_Tools. Không ghi tệp PGP.
;; Nếu phím tắt đã dùng, thử tiền tố V. Không tạo lệnh khi không kiểm tra được PGP.
(defun t27-vn2d:pgp (/ path stream line pos names)
  (if (and (setq path (findfile "acad.pgp")) (setq stream (open path "r")))
    (progn
      (while (setq line (read-line stream))
        (setq line (vl-string-trim " \t" line))
        (if (and (/= (substr line 1 1) ";") (setq pos (vl-string-search "," line)) (> pos 0))
          (setq names (cons (strcase (vl-string-trim " \t" (substr line 1 pos))) names))))
      (close stream)))
  names)

(defun t27-vn2d:free (key pgp)
  (and pgp (not (member key pgp)) (not (getcname key))
       (not (car (atoms-family 1 (list (strcat "C:" key)))))))

(defun t27-vn2d:load (/ pgp pair key target alt)
  (setq pgp (t27-vn2d:pgp))
  (foreach pair
    '(
      ("D1" "AT_Dim_Lien_Tuc")
      ("D2" "AT_Dim_Polyline")
      ("D3" "AT_Dim_Theo_Duong_Quet")
      ("OO" "AT_Offset_Lien_Tiep")
      ("XX" "AT_Ve_Tim_Giua_Hai_Duong")
      ("HT" "AT_Hatch_Vat_Lieu")
      ("VC" "AT_Ve_Cot_Thep")
      ("RC" "AT_Ve_Mat_Cat_Chu_Nhat")
      ("DD" "AT_Ve_Duong_Doc")
      ("CD" "AT_Ghi_Cao_Do")
      ("TL" "AT_Ve_Ky_Hieu_Taluy")
      ("NG" "AT_Ve_Ngat_Doan")
      ("ML" "AT_Ghi_Chu_Vat_Lieu")
      ("CT" "AT_Phong_To_Chi_Tiet")
    )
    (setq key (car pair) target (cadr pair) alt (strcat "V" key))
    (cond
      ((not (getcname target)) (princ (strcat "\nChưa có lệnh: " target)))
      ((or (t27-vn2d:free key pgp)
           (and (t27-vn2d:free alt pgp) (setq key alt)))
       (eval (list 'defun (read (strcat "C:" key)) nil (list 'command target) '(princ)))
       (princ (strcat "\n" key " → " target)))
      (T (princ (strcat "\nGiữ phím cũ, dùng tên đầy đủ: " target))))))

(t27-vn2d:load)
(princ)
