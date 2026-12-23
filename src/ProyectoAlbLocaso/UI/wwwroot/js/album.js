    let paginas = [];
    let fotosMedidasPC = [];
    let revisionPC = 0;
    let ajustePC;
    let indiceActual = 0;
    let slideshowTimer = null;
    let bufferNumeros = '';
    let timerNumeros = null;

    const pageEl = document.getElementById('page');
    // tv=0 fuerza la galería JavaScript y tv=1 las hojas generadas en el servidor.
    const modoTV = /[?&]tv=([01])(?:&|$)/.exec(location.search);
    const esTV = modoTV ? modoTV[1] === '1' :
        /Smart[ -]?TV|Tizen|Web0S|WebOS|NetCast|HbbTV|Android TV|GoogleTV/i.test(navigator.userAgent);
    let girando = false;
    const stageEl = document.getElementById('stage');
    const previousButton = document.getElementById('previous-page');
    const nextButton = document.getElementById('next-page');
    previousButton.addEventListener('click', () => renderizarPagina(indiceActual - 1, 'prev'));
    nextButton.addEventListener('click', () => renderizarPagina(indiceActual + 1, 'next'));

    const counterEl = document.getElementById('page-counter');
    const hudEl = document.getElementById('hud');
    const introCoverEl = document.getElementById('intro-cover');
    const introButtonEl = document.getElementById('intro-cover-button');
    const introCollageEl = document.getElementById('intro-collage');
    const introActionEl = document.getElementById('intro-action');
    let archivosPromise;
    let portadaAbierta = false;
    let entradaPendiente = false;

    function archivosDelAlbum() {
        if (!archivosPromise) {
            archivosPromise = fetch(document.body.dataset.fotosEndpoint, { headers: { 'Accept': 'application/json' } })
                .then(respuesta => {
                    if (!respuesta.ok) throw new Error(`No se pudo obtener la lista de fotos (${respuesta.status})`);
                    return respuesta.json();
                });
        }
        return archivosPromise;
    }

    async function prepararPortada() {
        try {
            const archivos = await archivosDelAlbum();
            const fotos = [...new Map(archivos.map(archivo => [archivo.nombre, archivo])).values()];
            if (!fotos.length) {
                introActionEl.textContent = 'Este álbum todavía no tiene fotos';
                return;
            }
            const posiciones = [...new Set([0, Math.floor((fotos.length - 1) / 2), fotos.length - 1])];
            for (const posicion of posiciones) {
                const imagen = document.createElement('img');
                imagen.src = fotos[posicion].url;
                imagen.alt = '';
                imagen.loading = 'eager';
                introCollageEl.appendChild(imagen);
            }
            introCollageEl.classList.add(`intro-collage-${posiciones.length}`);
            introActionEl.textContent = 'Toca para comenzar';
            introButtonEl.disabled = false;
            introButtonEl.focus();
        } catch (error) {
            introActionEl.textContent = 'No se pudo abrir el álbum';
            console.error(error);
        }
    }

    function abrirPresentacion() {
        if (!entradaPendiente || !paginas.length || !(document.fullscreenElement || document.webkitFullscreenElement)) return;
        if (esTV && medidasTV !== clasePantallaTV()) return;
        entradaPendiente = false;
        portadaAbierta = true;
        introCoverEl.classList.add('intro-opening');
        introButtonEl.disabled = true;
        setTimeout(() => {
            if (!portadaAbierta) return;
            introCoverEl.hidden = true;
            if (!slideshowTimer) toggleSlideshow();
        }, 650);
    }

    async function entrarAlAlbum() {
        if (introButtonEl.disabled) return;
        introButtonEl.disabled = true;
        try {
            if (!(document.fullscreenElement || document.webkitFullscreenElement)) {
                const elemento = document.documentElement;
                const solicitar = elemento.requestFullscreen || elemento.webkitRequestFullscreen || elemento.webkitRequestFullScreen;
                if (!solicitar) throw new Error('Pantalla completa no disponible');
                // La solicitud debe ocurrir directamente dentro del gesto del usuario.
                const solicitud = solicitar.call(elemento);
                if (solicitud && typeof solicitud.then === 'function') {
                    await solicitud;
                } else if (!(document.fullscreenElement || document.webkitFullscreenElement)) {
                    // Algunos navegadores de TV confirman el cambio solo mediante el evento.
                    await new Promise(resolve => {
                        const terminar = () => {
                            clearTimeout(espera);
                            document.removeEventListener('fullscreenchange', terminar);
                            document.removeEventListener('webkitfullscreenchange', terminar);
                            resolve();
                        };
                        const espera = setTimeout(terminar, 1500);
                        document.addEventListener('fullscreenchange', terminar, { once: true });
                        document.addEventListener('webkitfullscreenchange', terminar, { once: true });
                    });
                }
            }
            if (!(document.fullscreenElement || document.webkitFullscreenElement)) throw new Error('Pantalla completa no activa');
            entradaPendiente = true;
            introActionEl.textContent = 'Preparando la presentación…';
            abrirPresentacion();
        } catch (error) {
            entradaPendiente = false;
            introActionEl.textContent = 'Toca para comenzar';
            introButtonEl.disabled = false;
            console.info('No se pudo activar pantalla completa.', error);
        }
    }

    introButtonEl.addEventListener('click', entrarAlAlbum);
    function revisarSalidaDePantallaCompleta() {
        if (document.fullscreenElement || document.webkitFullscreenElement) return;
        if (entradaPendiente && !portadaAbierta) {
            entradaPendiente = false;
            introActionEl.textContent = 'Toca para continuar';
            introButtonEl.disabled = false;
            return;
        }
        if (!portadaAbierta) return;
        portadaAbierta = false;
        entradaPendiente = false;
        if (slideshowTimer) {
            clearInterval(slideshowTimer);
            slideshowTimer = null;
        }
        introCoverEl.hidden = false;
        introCoverEl.classList.remove('intro-opening');
        introActionEl.textContent = 'Toca para continuar';
        introButtonEl.disabled = false;
        introButtonEl.focus();
    }
    document.addEventListener('fullscreenchange', revisarSalidaDePantallaCompleta);
    document.addEventListener('webkitfullscreenchange', revisarSalidaDePantallaCompleta);

    function mostrarHUD(mensaje, duracion = 2000) {
        hudEl.textContent = mensaje;
    hudEl.classList.add('visible');
    clearTimeout(hudEl._hideTimer);
            hudEl._hideTimer = setTimeout(() => hudEl.classList.remove('visible'), duracion);
        }

    function formatearTitulo(nombreArchivo) {
            return nombreArchivo
    .replace(/\.(jpe?g|png)$/i, '')
    .replace(/[-_]+/g, ' ')
    .trim();
        }

    function escaparAtributo(valor) {
        return String(valor).replace(/[&<>"']/g, caracter => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        })[caracter]);
    }

    function medirImagen(url, texto, ordenOriginal) {
            return new Promise((resolve) => {
                const img = new Image();
                img.onload = () => {
                    const ratio = img.naturalHeight > 0 ? (img.naturalWidth / img.naturalHeight) : 1.33;
    resolve({url, texto, ratio, ordenOriginal});
                };
                img.onerror = () => resolve(null);
    img.src = url;
            });
        }

    // Barrido global (Bin-Packing First-Fit con búsqueda hacia adelante)
    function armarPaginasConBarrido(listaFotos) {
            const resultado = [];
            const esPanoramica = (f) => f.ratio >= 1.55;

            // Calculamos la proporción real disponible del escenario en pantalla
            const proporcion = (stageEl.clientWidth > 0 && stageEl.clientHeight > 0)
    ? (stageEl.clientWidth / stageEl.clientHeight)
    : 2.05;
    const stageRatio = Math.round(Math.max(1.6, Math.min(2.6, proporcion)) * 20) / 20;

    // Presupuesto ideal de suma de ratios por hoja para llenar el ancho sin achicar de más
    const presupuestoOptimo = Math.max(2.25, stageRatio * 1.12);
    const presupuestoTolerancia = Math.max(3.10, stageRatio * 1.32);

    // 1. Separar las panorámicas (van solas a pantalla completa)
    const pendientes = [];
    for (const foto of listaFotos) {
                if (esPanoramica(foto)) {
        resultado.push({
            layout: 'wide',
            items: [foto],
            ordenBase: foto.ordenOriginal
        });
                } else {
        pendientes.push(foto);
                }
            }

    // 2. Barrer todas las fotos restantes buscando combinaciones que llenen la hoja
    const usadas = new Array(pendientes.length).fill(false);

    for (let i = 0; i < pendientes.length; i++) {
                if (usadas[i]) continue;

    usadas[i] = true;
    const grupo = [pendientes[i]];
    let sumaRatios = pendientes[i].ratio;

    // Primera búsqueda: llenar hasta presupuestoOptimo (máximo 4 si son verticales muy angostas, o 3 normales)
    for (let j = i + 1; j < pendientes.length; j++) {
                    if (usadas[j]) continue;

    const candidata = pendientes[j];
    const maxFotosPorHoja = (sumaRatios + candidata.ratio <= stageRatio * 1.05) ? 4 : 3;

    if (grupo.length < maxFotosPorHoja && (sumaRatios + candidata.ratio) <= presupuestoOptimo) {
        usadas[j] = true;
    grupo.push(candidata);
    sumaRatios += candidata.ratio;
                    }

                    // Si ya cubrimos más del 88% del presupuesto, la hoja está visualmente llena
                    if (sumaRatios >= presupuestoOptimo * 0.88) break;
                }

    // Segunda búsqueda de respaldo: si la foto quedó sola (ej. una 4:3 de 1.33 y solo quedan otras 4:3),
    // relajamos tolerancia para juntar 2 en vez de dejarla sola
    if (grupo.length === 1) {
                    for (let j = i + 1; j < pendientes.length; j++) {
                        if (usadas[j]) continue;
    const candidata = pendientes[j];
    if ((sumaRatios + candidata.ratio) <= presupuestoTolerancia) {
        usadas[j] = true;
    grupo.push(candidata);
    sumaRatios += candidata.ratio;
    break;
                        }
                    }
                }

    resultado.push({
        layout: 'group',
    items: grupo,
    ordenBase: grupo[0].ordenOriginal
                });
            }

            // 3. Mantener el orden cronológico general según la primera foto de cada hoja
            resultado.sort((a, b) => a.ordenBase - b.ordenBase);
    return resultado;
        }

    // Calcula ancho y alto exactos en píxeles de cada foto para 0% recorte
    function aplicarDimensionesExactas(pagina) {
            if (pagina.layout === 'wide') return;

    const stageW = stageEl.clientWidth;
    const stageH = stageEl.clientHeight;
    if (stageW <= 0 || stageH <= 0) return;

    const n = pagina.items.length;
    const cardPadX = 18; // 8 px de marco y 1 px de borde por lado
    const cardPadY = cardPadX + Math.ceil(stageW * 0.012); // espacio para la inclinación
    const margenEntreCards = 24 * n;

            const sumaRatios = pagina.items.reduce((acc, f) => acc + f.ratio, 0);

    const maxAltoPorAltura = stageH - cardPadY;
    const maxAltoPorAncho = (stageW - (cardPadX * n) - margenEntreCards) / sumaRatios;
    const altoFinal = Math.max(120, Math.floor(Math.min(maxAltoPorAltura, maxAltoPorAncho)));

    const boxes = stageEl.querySelectorAll('.img-box');
    const cards = stageEl.querySelectorAll('.photo-card');

            pagina.items.forEach((foto, idx) => {
                const anchoFoto = Math.floor(altoFinal * foto.ratio);
    if (boxes[idx]) {
        boxes[idx].style.width = `${anchoFoto}px`;
    boxes[idx].style.height = `${altoFinal}px`;
                }
    if (cards[idx]) {
        cards[idx].style.width = `${anchoFoto + cardPadX}px`;
                }
            });
        }

    function precargarVecinas(indice) {
            if (paginas.length <= 1) return;
    const siguiente = (indice + 1) % paginas.length;
    const anterior = (indice - 1 + paginas.length) % paginas.length;
            [siguiente, anterior].forEach(idx => {
        paginas[idx].items.forEach(foto => {
            const img = new Image();
            img.src = foto.url;
        });
            });
        }

    function mostrarPagina(indice) {
        indiceActual = indice;
        const pagina = paginas[indice];
        stageEl.className = `album-stage stage-${pagina.layout}`;
        stageEl.innerHTML = pagina.items.map(foto => `
        <div class="photo-card">
            <div class="img-box">
                <div class="corner tl"></div>
                <div class="corner tr"></div>
                <div class="corner bl"></div>
                <div class="corner br"></div>
                <img src="${foto.url}" alt="${escaparAtributo(foto.texto)}">
            </div>
        </div>
        `).join('');

        aplicarDimensionesExactas(pagina);

        previousButton.disabled = nextButton.disabled = paginas.length < 2;
        counterEl.textContent = `Página ${indiceActual + 1} de ${paginas.length}`;
    }

    let medidasTV = '';
    let revisionTV = 0;
    let ajusteTV;
    let fotoReferencia = null;
    let vistaPrevia = null;

    function clasePantallaTV() {
        const ancho = stageEl.clientWidth, alto = stageEl.clientHeight;
        if (!ancho || !alto) return '';
        const anchoClase = Math.max(320, Math.min(1600, Math.ceil(ancho / 160) * 160));
        const aspectoClase = Math.round(Math.max(1.6, Math.min(2.6, ancho / alto)) * 20) / 20;
        return `${anchoClase}x${aspectoClase}`;
    }

    function cargarHojaTV(indice) {
        const imagen = paginas[indice];
        if (!imagen) return Promise.reject(new Error('Página inexistente'));
        if (!imagen._carga) {
            imagen._carga = new Promise((resolve, reject) => {
                imagen.onload = async () => {
                    imagen.onload = imagen.onerror = null;
                    try {
                        if (imagen.decode) await imagen.decode();
                        imagen._lista = true;
                        resolve(imagen);
                    } catch (error) { reject(error); }
                };
                imagen.onerror = () => {
                    imagen.onload = imagen.onerror = null;
                    reject(new Error('No se pudo cargar la página ' + (indice + 1)));
                };
                imagen.src = imagen.dataset.url;
            }).catch(error => {
                imagen._carga = null;
                imagen._lista = false;
                throw error;
            });
        }
        return imagen._carga;
    }

    function precargarVecinasTV(indice) {
        if (paginas.length < 2) return;
        for (const vecino of [(indice + 1) % paginas.length, (indice - 1 + paginas.length) % paginas.length]) {
            cargarHojaTV(vecino).catch(error => console.info(error));
        }
    }

    function liberarHojasLejanasTV(indice) {
        paginas.forEach((imagen, posicion) => {
            const distancia = Math.min(Math.abs(posicion - indice), paginas.length - Math.abs(posicion - indice));
            if (distancia > 2 && imagen._lista) {
                imagen.removeAttribute('src');
                imagen._carga = null;
                imagen._lista = false;
            }
        });
    }

    function ajustarVistaTV(imagen) {
        const escala = Math.min(stageEl.clientWidth / imagen.naturalWidth, stageEl.clientHeight / imagen.naturalHeight);
        stageEl.style.setProperty('--ancho-hoja', Math.round(imagen.naturalWidth * escala) + 'px');
        stageEl.style.setProperty('--alto-hoja', Math.round(imagen.naturalHeight * escala) + 'px');
    }

    function programarAjusteTV() {
        const visible = paginas[indiceActual] || vistaPrevia;
        if (visible?.naturalWidth && visible?.naturalHeight) ajustarVistaTV(visible);
        // Fullscreen y resize suelen llegar juntos y a veces con medidas intermedias.
        clearTimeout(ajusteTV);
        ajusteTV = setTimeout(iniciarTV, 120);
    }

    async function iniciarTV() {
        const ancho = stageEl.clientWidth, alto = stageEl.clientHeight;
        const medidas = clasePantallaTV();
        if (!ancho || !alto || medidas === medidasTV) return;
        medidasTV = medidas;
        const revision = ++revisionTV;
        girando = false;
        if (paginas.length) {
            vistaPrevia = paginas[indiceActual];
            fotoReferencia = fotoReferencia || vistaPrevia.dataset.archivo;
            // Liberar el resto del álbum antes de descargar el nuevo.
            paginas = [];
            previousButton.disabled = nextButton.disabled = true;
            clearTimeout(timerNumeros);
            bufferNumeros = '';
        }
        stageEl.innerHTML = `
            <div class="tv-loading" role="status">
                <strong>Preparando la presentación</strong>
                <progress></progress>
                <div>Organizando las fotografías…</div>
            </div>`;
        const progreso = stageEl.querySelector('progress');
        const estado = stageEl.querySelector('.tv-loading div');
        if (vistaPrevia) {
            vistaPrevia.classList.remove('turning', 'returning');
            stageEl.appendChild(vistaPrevia);
            ajustarVistaTV(vistaPrevia);
        }
        try {
            const url = new URL(document.body.dataset.albumEndpoint, location.href);
            url.searchParams.set('ancho', ancho);
            url.searchParams.set('alto', alto);
            const respuesta = await fetch(url.href, { cache: 'no-store' });
            if (!respuesta.ok) throw new Error('No se pudo preparar el álbum.');
            const album = await respuesta.json();
            if (revision !== revisionTV) return;
            if (!album.hojas.length) {
                if (vistaPrevia) vistaPrevia.remove();
                vistaPrevia = null;
                counterEl.textContent = 'Página 0 de 0';
                estado.textContent = 'No se encontraron fotografías JPG o PNG que se puedan mostrar.';
                progreso.hidden = true;
                return;
            }

            // La primera hoja abre la presentación; las demás se cargan cuando se necesitan.
            const destino = album.hojas.findIndex(hoja => hoja.archivos.includes(fotoReferencia));
            const preparadas = [];
            const libro = document.createDocumentFragment();
            progreso.max = album.hojas.length;
            progreso.value = 0;
            for (const hoja of album.hojas) {
                const imagen = new Image();
                imagen.className = hoja.panoramica ? 'tv-sheet tv-wide' : 'tv-sheet';
                imagen.alt = hoja.titulo;
                imagen.dataset.archivo = hoja.archivos[0];
                imagen.dataset.url = hoja.url;
                libro.appendChild(imagen);
                preparadas.push(imagen);
            }
            indiceActual = destino >= 0 ? destino : Math.min(indiceActual, preparadas.length - 1);
            if (destino < 0) fotoReferencia = preparadas[indiceActual].dataset.archivo;
            stageEl.appendChild(libro);
            paginas = preparadas;
            await cargarHojaTV(indiceActual);
            if (revision !== revisionTV) return;
            stageEl.querySelector('.tv-loading')?.remove();
            if (vistaPrevia) vistaPrevia.remove();
            vistaPrevia = null;
            paginas[indiceActual].classList.add('current');
            abrirPresentacion();
            ajustarVistaTV(paginas[indiceActual]);
            previousButton.disabled = nextButton.disabled = paginas.length < 2;
            counterEl.textContent = `Página ${indiceActual + 1} de ${paginas.length}`;
            precargarVecinasTV(indiceActual);
            if (album.omitidas) mostrarHUD(`Fotos ilegibles omitidas: ${album.omitidas}`, 5000);
        } catch (error) {
            if (revision !== revisionTV) return;
            medidasTV = '';
            console.error(error);
            progreso.hidden = true;
            estado.textContent = 'No se pudo completar la presentación.';
            const reintentar = document.createElement('button');
            reintentar.type = 'button';
            reintentar.textContent = 'Volver a intentar';
            reintentar.onclick = iniciarTV;
            estado.appendChild(reintentar);
            reintentar.focus();
        }
    }

    async function girarHojaTV(indice, retrocede) {
        girando = true;
        const revision = revisionTV;
        const anterior = paginas[indiceActual];
        const siguiente = paginas[indice];
        try {
            await cargarHojaTV(indice);
            if (revision !== revisionTV) return;
        } catch (error) {
            girando = false;
            console.error(error);
            mostrarHUD('No se pudo cargar la página. Intentá de nuevo.', 5000);
            return;
        }
        precargarVecinasTV(indice);
        const hoja = retrocede ? siguiente : anterior;
        let respaldo;
        function terminar(evento) {
            if (evento && evento.target !== hoja) return;
            clearTimeout(respaldo);
            hoja.removeEventListener('animationend', terminar);
            anterior.classList.remove('current');
            hoja.classList.remove('turning', 'returning');
            girando = false;
            liberarHojasLejanasTV(indiceActual);
        }

        siguiente.classList.add('current');
        hoja.addEventListener('animationend', terminar);
        if (retrocede) hoja.classList.add('returning');
        hoja.classList.add('turning');
        indiceActual = indice;
        fotoReferencia = siguiente.dataset.archivo;
        counterEl.textContent = `Página ${indice + 1} de ${paginas.length}`;
        // Algunos navegadores de TV omiten animationend.
        respaldo = setTimeout(terminar, 1100);
    }

    function renderizarPagina(nuevoIndice, direccion = 'next') {
        if (!paginas.length || girando) return;
        if (nuevoIndice < 0) nuevoIndice = paginas.length - 1;
        if (nuevoIndice >= paginas.length) nuevoIndice = 0;

        if (esTV) {
            if (nuevoIndice !== indiceActual) {
                girarHojaTV(nuevoIndice, direccion === 'prev');
            }
            return;
        }

        pageEl.classList.add(direccion === 'next' ? 'flip-next' : 'flip-prev');
        const revision = revisionPC;
        setTimeout(() => {
            if (revision !== revisionPC) return;
            mostrarPagina(nuevoIndice);
            pageEl.classList.remove('flip-next', 'flip-prev');
            precargarVecinas(indiceActual);
        }, 260);
    }

    function toggleSlideshow() {
            if (paginas.length === 0) return;
    if (slideshowTimer) {
        clearInterval(slideshowTimer);
    slideshowTimer = null;
    mostrarHUD('⏸ Presentación pausada');
            } else {
        mostrarHUD('▶ Presentación automática (5s)');
                slideshowTimer = setInterval(() => renderizarPagina(indiceActual + 1, 'next'), 5000);
            }
        }

    function recompaginarPC() {
        if (!fotosMedidasPC.length) return;
        const fotoActual = paginas[indiceActual]?.items[0]?.ordenOriginal;
        paginas = armarPaginasConBarrido(fotosMedidasPC);
        revisionPC++;
        pageEl.classList.remove('flip-next', 'flip-prev');
        const destino = paginas.findIndex(pagina => pagina.items.some(foto => foto.ordenOriginal === fotoActual));
        mostrarPagina(destino >= 0 ? destino : 0);
        abrirPresentacion();
    }

    async function inicializarAlbum() {
            try {
    const archivos = await archivosDelAlbum();
    const unicosOrdenados = [...new Map(archivos.map(archivo => [archivo.nombre, archivo])).values()]
                    .sort((a, b) => a.nombre.localeCompare(b.nombre, undefined, {
                        numeric: true,
    sensitivity: 'base'
                    }));

    if (unicosOrdenados.length === 0) {
        stageEl.innerHTML = '<div class="status-msg">No se encontraron fotos JPG o PNG en este álbum.</div>';
    return;
                }

    const fotosMedidas = [];
    const LOTE = 15;
    for (let i = 0; i < unicosOrdenados.length; i += LOTE) {
                    const grupo = unicosOrdenados.slice(i, i + LOTE);
    const resultados = await Promise.all(
                        grupo.map((archivo, idxEnLote) =>
    medirImagen(archivo.url, formatearTitulo(archivo.nombre), i + idxEnLote)
    )
    );
    fotosMedidas.push(...resultados.filter(Boolean));
                }

    if (fotosMedidas.length === 0) {
        throw new Error('El servidor encontró fotos, pero ninguna pudo cargarse');
                }

    fotosMedidasPC = fotosMedidas;
    paginas = armarPaginasConBarrido(fotosMedidasPC);
    revisionPC++;
    mostrarHUD(`Álbum compaginado: ${fotosMedidas.length} fotos en ${paginas.length} hojas`, 2600);
    renderizarPagina(0);
    abrirPresentacion();
            } catch (error) {
        stageEl.innerHTML = '<div class="status-msg">Error cargando las fotos. Revisá la consola del navegador.</div>';
    console.error(error);
            }
        }

        window.addEventListener('resize', () => {
            if (!esTV && paginas[indiceActual]) {
        aplicarDimensionesExactas(paginas[indiceActual]);
        clearTimeout(ajustePC);
        ajustePC = setTimeout(recompaginarPC, 150);
            }
        });
    if (!esTV) {
        document.addEventListener('fullscreenchange', () => {
            clearTimeout(ajustePC);
            ajustePC = setTimeout(recompaginarPC, 150);
        });
        document.addEventListener('webkitfullscreenchange', () => {
            clearTimeout(ajustePC);
            ajustePC = setTimeout(recompaginarPC, 150);
        });
    }

    function cambiarPantallaCompleta() {
        const estaEnPantallaCompleta = document.fullscreenElement || document.webkitFullscreenElement;

        if (estaEnPantallaCompleta) {
            const salirPantallaCompleta = document.exitFullscreen
                || document.webkitExitFullscreen
                || document.webkitCancelFullScreen;

            if (salirPantallaCompleta) {
                const salida = salirPantallaCompleta.call(document);
                if (salida && typeof salida.catch === 'function') {
                    salida.catch(error => console.info('No se pudo salir de pantalla completa.', error));
                }
            }
            return;
        }

        const elemento = document.documentElement;
        const solicitarPantallaCompleta = elemento.requestFullscreen
            || elemento.webkitRequestFullscreen
            || elemento.webkitRequestFullScreen;

        if (!solicitarPantallaCompleta) {
            mostrarHUD('Pantalla completa no disponible en este navegador');
            return;
        }

        try {
            const solicitud = solicitarPantallaCompleta.call(elemento);
            if (solicitud && typeof solicitud.catch === 'function') {
                solicitud.catch(error => {
                    mostrarHUD('No se pudo activar la pantalla completa');
                    console.info('No se pudo activar pantalla completa.', error);
                });
            }
        } catch (error) {
            mostrarHUD('No se pudo activar la pantalla completa');
            console.info('No se pudo activar pantalla completa.', error);
        }
    }

    const fullscreenButtonEl = document.getElementById('fullscreen-button');
    if (fullscreenButtonEl) {
        fullscreenButtonEl.addEventListener('click', (event) => {
            event.preventDefault();
            cambiarPantallaCompleta();
        });
    }

    if (esTV) {
        stageEl.classList.add('tv-book');
        window.addEventListener('resize', programarAjusteTV);
        document.addEventListener('fullscreenchange', programarAjusteTV);
        document.addEventListener('webkitfullscreenchange', programarAjusteTV);
    }

        // Control remoto
        document.addEventListener('keydown', (e) => {
            const code = e.keyCode || e.which;
            const key = e.key || '';
            if (!portadaAbierta) {
                if ((code === 13 || key === 'Enter') && e.target === introButtonEl) {
                    e.preventDefault();
                    introButtonEl.click();
                }
                return;
            }
            if ((code === 13 || key === 'Enter') && e.target.tagName === 'BUTTON') {
                e.preventDefault();
                e.target.click();
                return;
            }

            const esBotonAzul = code === 406 || code === 10252
                || key === 'Blue' || key === 'ColorF2Blue'
                || code === 70 || key.toLowerCase() === 'f';

            if (esBotonAzul) {
                e.preventDefault();
                cambiarPantallaCompleta();
                return;
            }

            if (paginas.length === 0) return;

            if (code >= 48 && code <= 57) {
        e.preventDefault();
    bufferNumeros += (code - 48).toString();
    mostrarHUD(`Ir a página: ${bufferNumeros}_`);

    clearTimeout(timerNumeros);
                timerNumeros = setTimeout(() => {
                    const paginaDestino = parseInt(bufferNumeros, 10) - 1;
    bufferNumeros = '';
                    if (paginaDestino >= 0 && paginaDestino < paginas.length) {
        renderizarPagina(paginaDestino, paginaDestino >= indiceActual ? 'next' : 'prev');
                    } else {
        mostrarHUD('Página inexistente');
                    }
                }, 900);
    return;
            }

    switch (code) {
                case 39:  // Derecha
    case 40:  // Abajo
    case 13:  // OK / Enter
    case 427: // CH+
    e.preventDefault();
    renderizarPagina(indiceActual + 1, 'next');
    break;

    case 37:  // Izquierda
    case 38:  // Arriba
    case 428: // CH-
    e.preventDefault();
    renderizarPagina(indiceActual - 1, 'prev');
    break;

    case 404: // Botón Verde
    case 415: // Play
    case 19:  // Pause
    e.preventDefault();
    toggleSlideshow();
    break;

    case 10009: // Back Samsung
    case 461:   // Back LG
    case 8:     // Backspace
    case 27:    // Escape
    if (esTV && (document.fullscreenElement || document.webkitFullscreenElement)) {
        if (code !== 27) {
            e.preventDefault();
            cambiarPantallaCompleta();
        }
        return;
    }
    if (indiceActual !== 0) {
        e.preventDefault();
    renderizarPagina(0, 'prev');
    mostrarHUD('Volviendo a la portada');
                    }
    break;
            }
        });

    prepararPortada();
    if (esTV) iniciarTV();
    else inicializarAlbum();
