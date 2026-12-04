API - Пользователь
==================

.. contents:: Содержание


.. _api_user_intro:

Введение
########

Информация о текущем пользователе

.. _api_user_info:

Информация о пользователе
#########################


Запрос::

    GET https://api.service-kp.com/v1/user

Ответ::

    HTTP/1.1 200 OK
    Content-Type: application/json

    [
        'status': 200,
        'user': {
            'username': 'lalala',
            'reg_date': '1235345666',
            'subscription': {
                'active': true,
                'end_time': 12356456456,
                'days': 3.5
            },
            'profile': {
                'name': 'Ivan ivanov',
                'avatar': 'http://gravatar.com/avatar/adasd2fr3495igjfiug',
            }
        }
    ]

