# Detection_Of_Skin_Diseases
Серверна частина системи: визначення породи (собаки, коти), сегментація
ураження (собаки), класифікація стану шкіри та байєсівське оновлення оцінки.

## Вимоги
- .NET 8 SDK
- Windows (бібліотека System.Drawing.Common у .NET 8 працює лише у Windows)

## 1. Завантаження проєкту
```bash
git clone https://github.com/Alexisqr/Detection_Of_Skin_Diseases.git
cd Detection_Of_Skin_Diseases/WebApplication1/WebApplication1
```

## 2. Завантаження моделей і класів
[Папка Google Drive з моделями](https://drive.google.com/drive/folders/1RiJgcOEWbKmMBIxa5Ca2v5oLAXpfvwld?usp=sharing)

Моделі та файли класів не входять до репозиторію (великий розмір).
1. Відкрити папку Google Drive (посилання вище) і завантажити всі файли.
2. Створити папку Model у каталозі WebApplication1/WebApplication1
   (поруч із Program.cs) і покласти туди файли.

Очікувані файли (за налаштуваннями appsettings.json):

| Файл | Призначення |
|---|---|
| best_model_first.onnx         | порода собак                              |
| breeds.json                   | класи порід собак                         |
| best_model_cat.onnx           | порода котів                              |
| breeds_cat.json               | класи порід котів                         |
| dog_resnet50_finetuned.onnx   | стан шкіри собак (ResNet50)               |
| sd_dog.json                   | 6 класів шкіри собак                      |
| cat_resnet50.onnx             | стан шкіри котів (ResNet50)               |
| sd_cat.json                   | 4 класи шкіри котів                       |
| best.onnx                     | сегментація уражень (YOLO11n-seg)         |
| breed_predispositions.json    | записи породної схильності (OR)           |

## 3. Як об'єднано моделі
Назви файлів і порогів задано в appsettings.json:
- BreedModels: для Dog, Cat, SkinDog, SkinCat вказано файл моделі, файл
  класів і (для шкіри) режим попередньої обробки "caffe";
- SegmentationModel: best.onnx, вхід 640, поріг впевненості 0.25, IoU 0.45.
Якщо замінити модель, достатньо змінити назву файлу в appsettings.json.
Порядок класів у JSON-файлі має збігатися з порядком виходів моделі.

## 4. Запуск
```bash
dotnet run --launch-profile http
```

Сервер: http://localhost:5141, Swagger: http://localhost:5141/swagger.
Клієнтську частину (зібрану) віддає той самий сервер зі статичних файлів wwwroot.
База даних animals.db (SQLite) створюється автоматично.

## 5. Основні маршрути (api/v1/Prediction)
POST predict, predictSD, segment, analyzeSegmented/{id}, analyze;
GET segment/{id}/{imageType}; POST api/v1/Animal.
