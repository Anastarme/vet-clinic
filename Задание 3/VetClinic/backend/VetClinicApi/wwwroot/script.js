document.getElementById("loginForm").onsubmit = async function (event) {
    event.preventDefault();

    let login = document.getElementById("login").value.trim();
    let password = document.getElementById("password").value;
    let error = document.getElementById("loginError");

    if (!login || !password.trim()) {
        error.textContent = "Заполните все поля";
        return;
    }

    try {
        // Отправка данных на сервер
        let response = await fetch("/login", {
            method: "POST",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify({ name: login, password: password })
        });

        let data = await response.json();

        if (response.ok) {
            error.textContent = "";
            document.getElementById("loginPage").hidden = true;
            document.getElementById("mainPage").hidden = false;
            loadServices();
        } else {
            error.textContent = data.message || "Ошибка авторизации";
        }
    } catch {
        error.textContent = "Ошибка подключения к серверу";
    }
};
async function loadServices() {
    try {
        let search = document.getElementById("search").value.trim();
        let minPrice = document.getElementById("minPrice").value;
        let maxPrice = document.getElementById("maxPrice").value;
        
        if (minPrice !== "" && maxPrice !== "" &&
            Number(minPrice) > Number(maxPrice)) {
                alert("Минимальная цена не может быть больше максимальной");
                return;
            }
            
            let params = new URLSearchParams();
            
            if (search) params.set("search", search);
            if (minPrice) params.set("minPrice", minPrice);
            if (maxPrice) params.set("maxPrice", maxPrice);

            let response = await fetch("/services?" + params);


            if (!response.ok) {
                alert("Ошибка загрузки услуг");
                return;
            }

            let services = await response.json();
            let table = document.getElementById("servicesTable");

            table.innerHTML = "";

            for (let service of services) {
                let row = table.insertRow();

                row.insertCell().textContent = service.title;
                row.insertCell().textContent = service.price + " ₽";

                let actions = row.insertCell();
                let editButton = document.createElement("button");

                editButton.textContent = "Изменить";
                editButton.onclick = () => openEdit(service);

                actions.appendChild(editButton);

                let cartButton = document.createElement("button");
                cartButton.textContent = "В корзину";
                cartButton.onclick = () => openBooking(service);
                actions.appendChild(cartButton);
            }
        } catch {
            alert("Ошибка подключения к серверу");
        }
    }
    document.getElementById("searchButton").onclick = loadServices;
    // Идентификатор выбранной услуги
let selectedServiceId;

// Открытие окна изменения услуги
function openEdit(service) {
    selectedServiceId = service.serviceId;

    document.getElementById("editTitle").value = service.title;
    document.getElementById("editPrice").value = service.price;
    document.getElementById("editError").textContent = "";

    document.getElementById("mainPage").hidden = true;
    document.getElementById("editPage").hidden = false;
}

function backToCatalog() {
    document.getElementById("editPage").hidden = true;
    document.getElementById("mainPage").hidden = false;
}
document.getElementById("backButton").onclick = backToCatalog;

document.getElementById("saveButton").onclick = async function () {
    let title = document.getElementById("editTitle").value.trim();
    let price = Number(document.getElementById("editPrice").value);
    let error = document.getElementById("editError");

    if (!title || price <= 0) {
        error.textContent = "Введите название и корректную цену услуги";
        return;
    }

    if (!confirm("Сохранить изменения услуги?")) {
        return;
    }
    try {
        let response = await fetch("/services/" + selectedServiceId, {
            method: "PUT",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify({ title, price })
        });

        if (response.ok) {
            alert("Услуга успешно обновлена");
            backToCatalog();
            loadServices();
        } else {
            error.textContent = "Ошибка обновления услуги";
        }
    } catch {
        error.textContent = "Ошибка подключения к серверу";
    }
};
const booking = document.getElementById("bookingPage");
const pet = document.getElementById("pet");
const vet = document.getElementById("vet");
const bookingError = document.getElementById("bookingError");
const addService = document.getElementById("addService");
const bookingBack = document.getElementById("bookingBack");

bookingBack.onclick = function () {
    booking.hidden = true;
    document.getElementById("mainPage").hidden = false;
};

async function bookingRequest(url, options) {
    const response = await fetch(url, options);
    if (response.status === 401 || response.redirected) {
        throw new Error("Сеанс завершён. Обновите страницу и войдите снова.");
    }
    if (response.status === 400) {
        const message = await response.json();
        throw new Error(typeof message === "string" ? message : "Проверьте данные записи");
    }
    if (!response.ok) throw new Error("Ошибка сервера. Попробуйте ещё раз.");
    return response.json();
}

async function openBooking(service) {
    selectedServiceId = service.serviceId;
    booking.reset();
    const today = new Date();
    today.setMinutes(today.getMinutes() - today.getTimezoneOffset());
    document.getElementById("visitDate").min = today.toISOString().slice(0, 10);
    document.getElementById("mainPage").hidden = true;
    booking.hidden = false;
    document.getElementById("chosenService").textContent = service.title + " · " + service.price + " ₽";
    pet.replaceChildren(new Option("Выберите питомца", ""));
    vet.replaceChildren(new Option("Выберите ветеринара", ""));
    bookingError.textContent = "";
    addService.disabled = true;

    try {
        const pets = await bookingRequest("/pets");
        const vets = await bookingRequest("/vets");
        if (!pets.length) throw new Error("У вас нет зарегистрированных питомцев.");
        if (!vets.length) throw new Error("Нет доступных ветеринаров.");
        for (let p of pets) pet.add(new Option(p.name, p.petId));
        for (let v of vets) vet.add(new Option(v.fullName + " — " + v.specialization, v.vetId));
        addService.disabled = false;
    } catch (error) {
        bookingError.textContent = error instanceof TypeError ? "Нет связи с сервером" : error.message;
    }
}

booking.onsubmit = async function (event) {
    event.preventDefault();
    const date = document.getElementById("visitDate").value;
    const time = document.getElementById("visitTime").value;
    if (new Date(date + "T" + time) <= new Date()) {
        bookingError.textContent = "Выберите будущую дату и время";
        return;
    }
    const data = {
        serviceId: selectedServiceId,
        petId: Number(pet.value),
        vetId: Number(vet.value),
        visitDate: date,
        visitTime: time + ":00"
    };
    bookingError.textContent = "";
    for (const field of booking.elements) field.disabled = true;
    try {
        const params = new URLSearchParams({vetId: data.vetId, date, time});
        const status = await bookingRequest("/check-time?" + params);
        if (status !== "Время свободно") {
            bookingError.textContent = status;
            return;
        }
        if (!confirm("Добавить услугу в корзину и занять время приёма?")) return;
        const message = await bookingRequest("/cart", {
            method: "POST",
            headers: {"Content-Type": "application/json"},
            body: JSON.stringify(data)
        });
        alert(message);
        bookingBack.onclick();
    } catch (error) {
        bookingError.textContent = error instanceof TypeError ? "Нет связи с сервером" : error.message;
    } finally {
        for (const field of booking.elements) field.disabled = false;
    }
};

const cartPage = document.getElementById("cartPage");
const catalog = document.getElementById("mainPage");

document.getElementById("cartBack").onclick = function () {
    cartPage.hidden = true;
    catalog.hidden = false;
};

document.getElementById("showCart").onclick = async function () {
    const list = document.getElementById("cartList");
    const status = document.getElementById("cartStatus");
    const total = document.getElementById("cartTotal");
    catalog.hidden = true;
    cartPage.hidden = false;
    list.replaceChildren();
    status.textContent = "Загрузка…";
    total.textContent = "";

    try {
        const items = await bookingRequest("/cart");
        status.textContent = items.length ? "" : "Корзина пуста";
        let sum = 0;
        for (const item of items) {
            const row = document.createElement("article");
            const title = document.createElement("strong");
            const price = document.createElement("span");
            const details = document.createElement("div");
            const cost = Math.round(item.price * 100) * item.quantity;
            sum += cost;
            price.textContent = (cost / 100).toLocaleString("ru-RU") + " ₽";
            title.textContent = item.title + (item.quantity > 1 ? " × " + item.quantity : "");
            details.textContent = item.pet + " · " + item.vet + " · " + item.date +
                (item.time ? " в " + item.time : " · Время не указано");
            row.append(price, title, details);
            list.append(row);
        }
        if (items.length) total.textContent = "Итого: " + (sum / 100).toLocaleString("ru-RU") + " ₽";
    } catch (error) {
        status.textContent = error instanceof TypeError ? "Нет связи с сервером" : error.message;
    }
};
