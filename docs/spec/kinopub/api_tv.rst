ТВ-трансляции
=============

.. contents:: Содержание


.. _api_tv_intro:

Введение
########

Транслируемые, на данный момент, каналы.
Обычно это какие-то события типа Евро 2016, Рио 2016.

.. _api_tv_list:

Список транслируемых каналов
############################


Запрос::

    GET https://api.service-kp.com/v1/tv

Ответ::

    HTTP/1.1 200 OK
    Content-Type: application/json

    [
        'status': 200,
        'channels': [
            {
                'id': 1,
                'title': 'Матч! ТВ',
                'name': 'matchtv',
                'logos': [
                    's': 'http://url/to/small-image',
                ],
                'stream': 'http://url/to/stream/playlist.m3u8',
            }
        ]
    ]

