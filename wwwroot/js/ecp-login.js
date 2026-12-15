(() => {
    const button = document.getElementById("ecp-login");
    const status = document.getElementById("ecp-login-status");
    const form = document.getElementById("ecp-login-form");
    const token = form.querySelector('input[name="__RequestVerificationToken"]').value;

    const setStatus = (message, isError = false) => {
        status.textContent = message;
        status.classList.toggle("error-text", isError);
    };

    button.addEventListener("click", async () => {
        button.disabled = true;
        setStatus("Подключение к NCALayer...");

        try {
            const challengeResponse = await fetch("/Account/BeginEcpLogin", {
                method: "POST",
                headers: {
                    "Content-Type": "application/x-www-form-urlencoded",
                    "X-Requested-With": "XMLHttpRequest"
                },
                body: new URLSearchParams({
                    "__RequestVerificationToken": token
                })
            });

            if (!challengeResponse.ok) {
                throw new Error(await readError(challengeResponse));
            }

            const { challenge } = await challengeResponse.json();
            const ncalayer = new NCALayerClient();
            await ncalayer.connect();
            setStatus("Выберите сертификат и подтвердите подпись...");

            const signature = await ncalayer.basicsSignCMS(
                NCALayerClient.basicsStorageAll,
                challenge,
                NCALayerClient.basicsCMSParamsDetached,
                NCALayerClient.basicsSignerSignAny
            );

            setStatus("Проверка сертификата и подписи...");
            const loginResponse = await fetch("/Account/CompleteEcpLogin", {
                method: "POST",
                headers: {
                    "Content-Type": "application/x-www-form-urlencoded",
                    "X-Requested-With": "XMLHttpRequest"
                },
                body: new URLSearchParams({
                    signature,
                    "__RequestVerificationToken": token
                })
            });

            if (!loginResponse.ok) {
                throw new Error(await readError(loginResponse));
            }

            const result = await loginResponse.json();
            window.location.href = result.redirectUrl;
        } catch (error) {
            const message = error?.canceledByUser
                ? "Подписание отменено пользователем."
                : error?.message || String(error);
            setStatus(`Не удалось выполнить вход: ${message}`, true);
            button.disabled = false;
        }
    });

    async function readError(response) {
        try {
            const result = await response.json();
            return result.error || result.title || "Сервер отклонил запрос.";
        } catch {
            return "Сервер отклонил запрос.";
        }
    }
})();
