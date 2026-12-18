const bookSelect = document.getElementById("LibroId");
const customerSelect = document.getElementById("ClienteId");
const quantityInput = document.getElementById("Cantidad");
const summary = document.getElementById("resumen-compra");
const books = JSON.parse(document.getElementById("datos-libros").textContent);
const format = new Intl.NumberFormat(document.documentElement.lang, {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
});

function updateSummary() {
    const book = books[bookSelect.value];
    const quantity = quantityInput.valueAsNumber;
    const validQuantity = Number.isInteger(quantity) && quantity > 0;
    summary.querySelector("[data-book-title]").textContent = book ? book.Titulo : (document.documentElement.lang === "es" ? "Selecciona un libro" : "Choose a book");
    summary.querySelector("[data-precio]").textContent = book ? format.format(book.Precio) : "—";
    summary.querySelector("[data-stock]").textContent = book ? book.Stock : "—";
    summary.querySelector("[data-quantity]").textContent = validQuantity ? quantity : "—";
    summary.querySelector("[data-total]").textContent = book && validQuantity ? format.format(book.Precio * quantity) : "—";
    summary.querySelector("[data-aviso-stock]").hidden = !(book && validQuantity && quantity > book.Stock);
}

function attachFilter(input, select) {
    if (!input || !select) return;
    const originalOptions = Array.from(select.options, option => option.cloneNode(true));
    input.addEventListener("input", () => {
        const selectedValue = select.value;
        const search = input.value.trim().toLocaleLowerCase();
        const options = originalOptions.filter(option => !option.value || option.value === selectedValue ||
            option.textContent.toLocaleLowerCase().includes(search));
        select.replaceChildren(...options.map(option => option.cloneNode(true)));
        select.value = selectedValue;
    });
}

attachFilter(document.getElementById("book-filter"), bookSelect);
attachFilter(document.getElementById("customer-filter"), customerSelect);
bookSelect.addEventListener("change", updateSummary);
quantityInput.addEventListener("input", updateSummary);
updateSummary();
