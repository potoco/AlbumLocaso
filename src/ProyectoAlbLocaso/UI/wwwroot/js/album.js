    let paginas = [];
    let indiceActual = 0;
    let slideshowTimer = null;
    let bufferNumeros = '';
    let timerNumeros = null;

    const pageEl = document.getElementById('page');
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
    const introProgressEl = document.getElementById('intro-progress');
    const introProgressTextEl = document.getElementById('intro-progress-text');
    const introProgressBarEl = document.getElementById('intro-progress-bar');
    let portadaAbierta = false;
    let entradaPendiente = false;

    function actualizarProgreso(porcentaje, descripcion) {
        const valor = Math.max(0, Math.min(100, Math.round(porcentaje)));
        introProgressEl.hidden = false;
        introProgressTextEl.textContent = `${valor} % · ${descripcion}`;
        introProgressBarEl.value = valor;
        if (entradaPendiente) introActionEl.textContent = `Preparando la presentación… ${valor} %`;
    }

    function terminarProgreso() {
        introProgressEl.hidden = true;
        introActionEl.textContent = 'Toca para comenzar';
    }

    function abrirPresentacion() {
        if (!entradaPendiente || !paginas.length) return;
        if (medidasTV !== clasePantallaTV()) return;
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
        if (!(document.fullscreenElement || document.webkitFullscreenElement)) {
            const solicitar = document.documentElement.requestFullscreen
                || document.documentElement.webkitRequestFullscreen || document.documentElement.webkitRequestFullScreen;
            if (solicitar) {
                try {
                    const solicitud = solicitar.call(document.documentElement);
                    if (solicitud?.catch) solicitud.catch(error => console.info('Pantalla completa no disponible.', error));
                } catch (error) { console.info('Pantalla completa no disponible.', error); }
            }
        }
        entradaPendiente = true;
        programarAjusteTV();
        introActionEl.textContent = 'Preparando la presentación…';
        abrirPresentacion();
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

    let medidasTV = '';
    let revisionTV = 0;
    let ajusteTV;
    let fotoReferencia = null;
    let vistaPrevia = null;

    function clasePantallaTV() {
        const densidad = Math.max(1, Math.min(4, window.devicePixelRatio || 1));
        const ancho = Math.round(stageEl.clientWidth * densidad);
        const alto = Math.round(stageEl.clientHeight * densidad);
        if (!ancho || !alto) return '';
        const anchoClase = Math.max(320, Math.min(3840, Math.ceil(ancho / 160) * 160));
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

    async function obtenerAlbumConProgreso(ancho, alto, alProgresar) {
        const url = new URL(document.body.dataset.albumProgressEndpoint, location.href);
        url.searchParams.set('ancho', ancho);
        url.searchParams.set('alto', alto);
        const respuesta = await fetch(url.href, { cache: 'no-store' });
        if (!respuesta.ok) throw new Error('No se pudo preparar el álbum.');
        if (!respuesta.body?.getReader || !window.TextDecoder) {
            const alternativa = new URL(document.body.dataset.albumEndpoint, location.href);
            alternativa.searchParams.set('ancho', ancho);
            alternativa.searchParams.set('alto', alto);
            const resultado = await fetch(alternativa.href, { cache: 'no-store' });
            if (!resultado.ok) throw new Error('No se pudo preparar el álbum.');
            return resultado.json();
        }

        const lector = respuesta.body.getReader();
        const decodificador = new TextDecoder();
        let pendiente = '';
        let album;
        while (true) {
            const { value, done } = await lector.read();
            pendiente += decodificador.decode(value || new Uint8Array(), { stream: !done });
            let salto;
            while ((salto = pendiente.indexOf('\n')) >= 0) {
                const linea = pendiente.slice(0, salto);
                pendiente = pendiente.slice(salto + 1);
                if (!linea) continue;
                const evento = JSON.parse(linea);
                if (evento.error) throw new Error(evento.error);
                if (typeof evento.progreso === 'number') alProgresar(evento.progreso);
                if (evento.hojas) album = evento;
            }
            if (done) break;
        }
        if (!album) throw new Error('La preparación terminó sin páginas.');
        return album;
    }

    async function iniciarTV() {
        const densidad = Math.max(1, Math.min(4, window.devicePixelRatio || 1));
        const ancho = Math.round(stageEl.clientWidth * densidad);
        const alto = Math.round(stageEl.clientHeight * densidad);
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
        progreso.max = 100;
        progreso.value = 0;
        actualizarProgreso(0, 'Organizando las fotografías');
        function mostrarProgresoTV(valor, descripcion) {
            if (revision !== revisionTV) return;
            progreso.value = valor;
            estado.textContent = `${descripcion} · ${valor} %`;
            actualizarProgreso(valor, descripcion);
        }
        if (vistaPrevia) {
            vistaPrevia.classList.remove('turning', 'returning');
            stageEl.appendChild(vistaPrevia);
            ajustarVistaTV(vistaPrevia);
        }
        try {
            const album = await obtenerAlbumConProgreso(ancho, alto,
                valor => mostrarProgresoTV(valor, 'Organizando las fotografías'));
            if (revision !== revisionTV) return;
            if (!album.hojas.length) {
                if (vistaPrevia) vistaPrevia.remove();
                vistaPrevia = null;
                counterEl.textContent = 'Página 0 de 0';
                estado.textContent = 'No se encontraron fotografías JPG o PNG que se puedan mostrar.';
                progreso.hidden = true;
                introActionEl.textContent = 'No hay fotos que se puedan mostrar';
                introProgressEl.hidden = true;
                introButtonEl.disabled = true;
                return;
            }

            // La primera hoja abre la presentación; las demás se cargan cuando se necesitan.
            const destino = album.hojas.findIndex(hoja => hoja.archivos.includes(fotoReferencia));
            const preparadas = [];
            const libro = document.createDocumentFragment();
            mostrarProgresoTV(90, 'Cargando la primera página');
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
            mostrarProgresoTV(100, 'Presentación lista');
            terminarProgreso();
            stageEl.querySelector('.tv-loading')?.remove();
            if (vistaPrevia) vistaPrevia.remove();
            vistaPrevia = null;
            paginas[indiceActual].classList.add('current');
            if (!introCollageEl.firstChild) {
                const portada = new Image();
                portada.src = paginas[indiceActual].src;
                portada.alt = '';
                introCollageEl.appendChild(portada);
                introCollageEl.classList.add('intro-collage-1');
                introCollageEl.hidden = false;
            }
            introButtonEl.disabled = false;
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
            introActionEl.textContent = 'No se pudo preparar la presentación';
            introProgressEl.hidden = true;
            introButtonEl.disabled = false;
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

        if (nuevoIndice !== indiceActual) girarHojaTV(nuevoIndice, direccion === 'prev');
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

    stageEl.classList.add('tv-book');
    window.addEventListener('resize', programarAjusteTV);
    document.addEventListener('fullscreenchange', programarAjusteTV);
    document.addEventListener('webkitfullscreenchange', programarAjusteTV);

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
    if (document.fullscreenElement || document.webkitFullscreenElement) {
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

    introButtonEl.disabled = false;
    introActionEl.textContent = 'Toca para comenzar';
