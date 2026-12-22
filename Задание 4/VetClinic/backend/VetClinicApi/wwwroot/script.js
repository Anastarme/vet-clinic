const el = id => document.getElementById(id);
let role;
let cartIds = [];

function showCatalog(user) {
    role = user.role;
    const roles = { Admin: "Администратор", Manager: "Менеджер", User: "Клиент", Vet: "Ветеринар" };
    el("account").textContent = roles[role] + " · " + user.login;
    el("loginPage").hidden = true;
    el("mainPage").hidden = false;
    el("newService").hidden = role !== "Admin";
    el("showOrders").hidden = role !== "Admin" && role !== "Manager";
    el("showCart").hidden = role !== "User";
    el("actionsHeading").hidden = role !== "User" && role !== "Admin";
    el("loginForm").reset();
    loadServices();
}

el("logout").onclick = async function () {
    try {
        const response = await fetch("/logout", {method:"POST"});
        if (response.ok) location.reload();
        else alert("Не удалось выйти");
    } catch { alert("Нет связи с сервером"); }
};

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
            showCatalog(data);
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

                if (role === "Admin" || role === "User") {
                    const button = document.createElement("button");
                    button.textContent = role === "Admin" ? "Изменить" : "В корзину";
                    button.onclick = () => role === "Admin" ? openEdit(service) : openBooking(service);
                    row.insertCell().append(button);
                }
            }
        } catch {
            alert("Ошибка подключения к серверу");
        }
    }
    document.getElementById("searchButton").onclick = loadServices;
    // Идентификатор выбранной услуги
let selectedServiceId;

// Открытие окна изменения услуги
el("newService").onclick = () => openEdit({title:"",price:""});

function openEdit(service) {
    el("editHeading").textContent = service.serviceId ? "Изменение услуги" : "Добавление услуги";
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

    if (!title || title.length > 150 || !price || price < 0 || price > 99999999.99 || !el("editPrice").validity.valid) {
        error.textContent = "Введите название и корректную цену услуги";
        return;
    }

    if (!confirm(selectedServiceId ? "Сохранить изменения услуги?" : "Добавить услугу в каталог?")) {
        return;
    }
    try {
        el("saveButton").disabled = true;
        let response = await fetch(selectedServiceId ? "/services/" + selectedServiceId : "/services", {
            method: selectedServiceId ? "PUT" : "POST",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify({ title, price })
        });

        if (response.ok) {
            el("notice").textContent = selectedServiceId ? "Услуга обновлена" : "Услуга добавлена";
            el("search").value = el("minPrice").value = el("maxPrice").value = "";
            backToCatalog();
            loadServices();
        } else {
            error.textContent = "Ошибка обновления услуги";
        }
    } catch {
        error.textContent = "Ошибка подключения к серверу";
    } finally { el("saveButton").disabled = false; }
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
    if ([400, 404, 409].includes(response.status)) {
        const message = await response.json();
        throw new Error(typeof message === "string" ? message : "Проверьте данные записи");
    }
    if (!response.ok) throw new Error("Ошибка сервера. Попробуйте ещё раз.");
    return response.json();
}

async function openBooking(service) {
    selectedServiceId = service.serviceId;
    el("notice").textContent = "";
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
    cartIds = [];
    el("checkout").hidden = true;
    list.replaceChildren();
    status.textContent = "Загрузка…";
    total.textContent = "";

    try {
        const items = await bookingRequest("/cart");
        cartIds = items.map(i => i.cartItemId);
        el("checkout").hidden = !items.length;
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

el("checkout").onclick = async function () {
    if (!cartIds.length || !confirm("Оформить заказ на выбранные услуги?")) return;
    this.disabled = true;
    el("cartBack").disabled = true;
    try {
        const result = await bookingRequest("/orders", {
            method: "POST",
            headers: {"Content-Type":"application/json"},
            body: JSON.stringify(cartIds)
        });
        cartIds = [];
        el("cartList").replaceChildren();
        el("cartTotal").textContent = "";
        this.hidden = true;
        el("cartStatus").textContent = "Заказ №" + result.orderId + " оформлен. Сумма: " +
            result.total.toLocaleString("ru-RU") + " ₽. Корзина пуста.";
    } catch (error) {
        el("cartStatus").textContent = error.message;
    } finally {
        this.disabled = false;
        el("cartBack").disabled = false;
    }
};

el("closeOrders").onclick = () => {
    el("orderPage").hidden = true;
    catalog.hidden = false;
};
el("showOrders").onclick = () => loadOrders();

async function loadOrders(message = "") {
    catalog.hidden = true;
    el("orderPage").hidden = false;
    const list = el("ordersList");
    list.replaceChildren();
    el("ordersStatus").textContent = "Загрузка…";
    try {
        const rows = await bookingRequest("/orders");
        el("ordersStatus").textContent = rows.length ? message : "Заказов пока нет";
        const orders = new Map();
        for (const row of rows) {
            if (!orders.has(row.id)) orders.set(row.id, []);
            orders.get(row.id).push(row);
        }
        for (const items of orders.values()) list.append(orderCard(items));
    } catch (error) {
        el("ordersStatus").textContent = error.message;
    }
}

function orderCard(items) {
    const order = items[0];
    const card = document.createElement("article");
    const title = document.createElement("h3");
    title.textContent = "Заказ №" + order.id + " · " + order.client;
    card.append(title);
    let sum = 0;
    const status = document.createElement("select");
    status.setAttribute("aria-label", "Статус заказа №" + order.id);
    for (const value of ["Новый", "В работе", "Выполнен"])
        status.add(new Option(value, value));
    status.value = order.status;

    for (const item of items) {
        const line = document.createElement("div");
        const price = item.price * item.quantity;
        sum += Math.round(price * 100);
        const info = document.createElement("p");
        info.textContent = item.title + " · " + item.pet + " · " + item.vet + " · " +
            price.toLocaleString("ru-RU") + " ₽";
        line.append(info);
        if (role === "Admin") {
            const start = document.createElement("input");
            start.type = "datetime-local";
            start.value = item.date + "T" + item.time;
            start.setAttribute("aria-label","Дата и время приёма");
            const change = document.createElement("button");
            change.textContent = "Перенести приём";
            change.onclick = () => {
                if (!start.value || new Date(start.value) <= new Date()) {
                    alert("Выберите будущую дату и время");
                    return;
                }
                updateOrder(order.id, {status:order.status, visitId:item.visitId, start:start.value});
            };
            line.append(start, change);
        } else {
            info.append(" · " + item.date.split("-").reverse().join(".") + " в " + item.time);
        }
        card.append(line);
    }
    const total = document.createElement("strong");
    total.textContent = "Итого: " + (sum / 100).toLocaleString("ru-RU") + " ₽";
    const save = document.createElement("button");
    save.textContent = "Сохранить статус";
    save.onclick = () => updateOrder(order.id, {status:status.value});
    card.append(total, status, save);
    return card;
}

async function updateOrder(id, data) {
    if (!confirm("Сохранить изменения заказа №" + id + "?")) return;
    try {
        await bookingRequest("/orders/" + id, {
            method: "PUT",
            headers: {"Content-Type":"application/json"},
            body: JSON.stringify(data)
        });
        await loadOrders("Заказ №" + id + " изменён");
    } catch (error) {
        alert(error.message);
    }
}
